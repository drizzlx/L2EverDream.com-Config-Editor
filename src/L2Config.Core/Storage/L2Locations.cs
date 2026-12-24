using System.Text.Json;

namespace L2Config.Core.Storage;

/// <summary>
/// The server and client folders the user chose. Either can be missing. <see cref="Resolve"/> turns the chosen server
/// folder into the world the launcher actually runs; here <see cref="ServerRoot"/> is that world's folder.
/// </summary>
public sealed record L2Locations(string? ServerRoot, string? ClientSystemDir)
{
	public const string DataFolderName = "L2Everdream-data";
	private const string InstallName = "L2Everdream";

	/// <summary>Why the live world could not be resolved, or null.</summary>
	public string? Problem { get; init; }

	/// <summary>The player data folder, when it is not simply beside the world folder.</summary>
	public string? DataDir { get; init; }

	/// <summary>The folder holding current.json and packs, when the world is versioned.</summary>
	public string? ServerFolder { get; init; }

	/// <summary>The launcher's install folder, when the picked folder told us where it is.</summary>
	public string? InstallFolder { get; init; }

	private Func<L2Locations>? Again { get; init; }

	/// <summary>
	/// Works out the live world and data folder from whatever folder the user picked: the launcher's install, data,
	/// server or world version folder. Follows the launcher (BundleLayout.worldRoot and pack/WorldLocation). A plain
	/// server folder that is none of these is used as it is.
	/// </summary>
	public static L2Locations Resolve(string? picked, string? clientSystemDir, string? localAppData = null, Func<string, string, bool>? sameDrive = null)
	{
		if (string.IsNullOrWhiteSpace(picked))
		{
			return new(null, clientSystemDir);
		}
		var local = localAppData ?? Environment.GetEnvironmentVariable("LOCALAPPDATA")
			?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
		sameDrive ??= (a, b) => string.Equals(Path.GetPathRoot(a), Path.GetPathRoot(b), StringComparison.OrdinalIgnoreCase);
		var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(picked));
		var localData = local.Length == 0 ? null : Path.Combine(local, DataFolderName);

		string? server = null, install = null;
		var launcher = false;
		var parent = Path.GetDirectoryName(full);
		if (IsNamed(parent, "backups"))
		{
			parent = Path.GetDirectoryName(parent);
		}
		if (IsNamed(parent, "packs") && HasPointer(Path.GetDirectoryName(parent)!))
		{
			server = Path.GetDirectoryName(parent);
		}
		else if (HasPointer(full))
		{
			server = full;
		}
		else if (HasPointer(Path.Combine(full, "server")))
		{
			server = Path.Combine(full, "server");
		}
		else
		{
			var beside = IsNamed(full, DataFolderName) ? Path.Combine(Path.GetDirectoryName(full) ?? "", InstallName) : full;
			launcher = File.Exists(Path.Combine(beside, "L2Everdream.exe"))
				|| (local.Length > 0 && SamePath(beside, Path.Combine(local, InstallName)));
			if (launcher || IsServerRoot(beside))
			{
				install = beside;
			}
			if (launcher && localData is not null)
			{
				var shared = Path.Combine(localData, "server");
				string[] candidates = sameDrive(beside, local)
					? [shared]
					: [Path.Combine(Path.GetDirectoryName(beside) ?? "", "L2Everdream-world", "server"), shared];
				server = candidates.FirstOrDefault(HasPointer);
			}
		}

		var root = install is not null && IsServerRoot(install) ? install : full;
		string? problem = null;
		if (server is not null)
		{
			var version = LiveVersion(server);
			var pack = version is null ? null : Path.Combine(server, "packs", version);
			if (pack is not null && Directory.Exists(pack))
			{
				root = pack;
			}
			else if (install is null || !IsServerRoot(install))
			{
				// The launcher would run its old install folder here; from this pick we cannot know where that is.
				root = pack ?? server;
				problem = version is null
					? $"{Path.Combine(server, "current.json")} does not name a world version."
					: $"current.json names world version {version}, but there is no packs\\{version} folder. Start your world from the L2Everdream launcher once, then choose this folder again.";
			}
		}

		var serverParent = server is null ? null : Path.GetDirectoryName(server);
		var data = IsNamed(serverParent, DataFolderName) ? serverParent
			: (server is not null || launcher) && localData is not null && Directory.Exists(localData) ? localData
			: IsNamed(full, DataFolderName) ? full
			: server is not null ? localData
			: null;

		return new(root, clientSystemDir)
		{
			Problem = problem,
			DataDir = data,
			ServerFolder = server,
			InstallFolder = install,
			Again = () => Resolve(picked, clientSystemDir, localAppData, sameDrive),
		};
	}

	/// <summary>True when resolving the picked folder again would give a different world or data folder.</summary>
	public bool HasMoved => Again?.Invoke() is { } now && (now.ServerRoot != ServerRoot || now.DataRoot != DataRoot);

	/// <summary>Call before writing: an update can move the live world while the app is open.</summary>
	public void EnsureCurrent()
	{
		if (HasMoved)
		{
			throw new WorldMovedException();
		}
	}

	/// <summary>True for a file inside a world version that is no longer the live one.</summary>
	public bool IsRetiredWorldFile(string path) =>
		ServerFolder is not null
		&& IsUnder(path, Path.Combine(ServerFolder, "packs"))
		&& !IsUnder(path, ServerRoot!);

	private static bool IsUnder(string path, string folder) =>
		Path.GetFullPath(path).StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

	private static bool IsNamed(string? folder, string name) => string.Equals(Path.GetFileName(folder), name, StringComparison.OrdinalIgnoreCase);

	private static bool SamePath(string a, string b) => string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

	private static bool HasPointer(string server) => File.Exists(Path.Combine(server, "current.json"));

	/// <summary>The version current.json names, or null where the launcher would ignore the file (PackCurrent.parse).</summary>
	private static string? LiveVersion(string server)
	{
		try
		{
			using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(server, "current.json")));
			string? Get(string name) => doc.RootElement.ValueKind == JsonValueKind.Object
				&& doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
			var version = Get("version");
			return string.IsNullOrWhiteSpace(version) || version == Get("previous") || version is "." or ".." or "backups"
				|| version.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? null : version;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
		{
			return null;
		}
	}

	public bool HasServer => ServerRoot is not null && IsServerRoot(ServerRoot);
	public bool HasClient => ClientSystemDir is not null && File.Exists(Path.Combine(ClientSystemDir, "l2.ini"));

	public string GameConfigDir => Path.Combine(ServerRoot ?? "", "game", "config");
	public string LoginConfigDir => Path.Combine(ServerRoot ?? "", "login", "config");

	/// <summary>
	/// The launcher keeps its player data in %LOCALAPPDATA%\L2Everdream-data; otherwise it is beside the install folder (…\L2Everdream → …\L2Everdream-data).
	/// A server folder without it simply has no protected copies and no world profile.
	/// </summary>
	public string DataRoot => DataDir ?? Path.Combine(Path.GetDirectoryName(Path.GetFullPath(ServerRoot ?? "."))!, DataFolderName);

	/// <summary>The launcher's protected copies: edits here survive updates and are applied on every start.</summary>
	public string PlayerGameConfigDir => Path.Combine(DataRoot, "db", "config", "game");
	public string PlayerLoginConfigDir => Path.Combine(DataRoot, "db", "config", "login");

	public string WorldProfilePath => Path.Combine(DataRoot, "worlds", "world-profile.json");

	/// <summary>True when <paramref name="folder"/> is an L2Everdream / L2J Mobius server folder (has game\config).</summary>
	public static bool IsServerRoot(string folder) =>
		Directory.Exists(Path.Combine(folder, "game", "config")) && File.Exists(Path.Combine(folder, "game", "config", "Server.ini"));

	/// <summary>
	/// Accepts either the client's main folder or its system folder and returns the system folder,
	/// or null when neither contains l2.ini.
	/// </summary>
	public static string? ResolveClientSystemDir(string folder)
	{
		if (File.Exists(Path.Combine(folder, "l2.ini")))
		{
			return folder;
		}
		var system = Path.Combine(folder, "system");
		return File.Exists(Path.Combine(system, "l2.ini")) ? system : null;
	}
}

/// <summary>The live world is no longer the one that was read. Derives from IOException so every write path reports it.</summary>
public sealed class WorldMovedException()
	: IOException("Your world has moved to another folder (usually an update) since it was read. It has been read again, so check the values and try once more.");
