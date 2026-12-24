using System.Runtime.InteropServices;
using L2Config.Core.Backups;
using L2Config.Core.Characters;
using L2Config.Core.Shops;
using L2Config.Core.Storage;

namespace L2Config.Core.Tests;

/// <summary>Which world and data folder the launcher's versioned packs make live, on temp-folder fixtures.</summary>
public sealed class WorldResolveTests : IDisposable
{
	private readonly string _root = Directory.CreateTempSubdirectory("l2cfg-world-").FullName;

	public void Dispose() => Directory.Delete(_root, recursive: true);

	private string At(params string[] parts) => Path.Combine([_root, .. parts]);
	private string Local => At("local");
	private string Install => At("local", "L2Everdream");
	private string Data => At("local", "L2Everdream-data");
	private string Server => At("local", "L2Everdream-data", "server");

	private static void Write(string path, string content)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		File.WriteAllText(path, content);
	}

	private static string World(string folder, string database)
	{
		Write(Path.Combine(folder, "game", "config", "Server.ini"), "GameserverPort = 7777\n");
		Write(Path.Combine(folder, "game", "config", "Database.ini"), $"URL = jdbc:mariadb://localhost:33061/{database}\nLogin = root\nPassword =\n");
		return folder;
	}

	private static string Pack(string server, string version, string database = "l2ed_live")
	{
		Point(server, version);
		return World(Path.Combine(server, "packs", version), database);
	}

	private static void Point(string server, string version) => Write(Path.Combine(server, "current.json"), $"{{\"version\":\"{version}\",\"previous\":\"\"}}");

	private void Launcher(string install) => Write(Path.Combine(install, "L2Everdream.exe"), "");

	private L2Locations Resolve(string picked, bool sameDrive = true) => L2Locations.Resolve(picked, null, Local, (_, _) => sameDrive);

	[Fact]
	public void WorldOnTheLocalAppDataDrive()
	{
		Launcher(Install);
		var live = Pack(Server, "1.1.346");
		Directory.CreateDirectory(Path.Combine(Data, "db", "config", "game"));

		foreach (var picked in new[] { Install, Data, Server, live })
		{
			var found = Resolve(picked);
			Assert.Equal(live, found.ServerRoot);
			Assert.Equal(Path.Combine(Data, "db", "config", "game"), found.PlayerGameConfigDir);
			Assert.True(found.HasServer);
		}
	}

	[Fact]
	public void WorldOnAnotherDrive()
	{
		var install = At("other", "L2Everdream");
		Launcher(install);
		var live = Pack(At("other", "L2Everdream-world", "server"), "1.1.346");
		Directory.CreateDirectory(Data);

		foreach (var picked in new[] { install, At("other", "L2Everdream-world"), At("other", "L2Everdream-world", "server"), live })
		{
			var found = Resolve(picked, sameDrive: false);
			Assert.Equal(live, found.ServerRoot);
			Assert.Equal(Path.Combine(Data, "worlds", "world-profile.json"), found.WorldProfilePath);
		}
	}

	[Fact]
	public void LegacyInstallWithNoPackStaysWhereItWas()
	{
		Launcher(Install);
		World(Install, "l2ed_old");
		Directory.CreateDirectory(Data);

		foreach (var picked in new[] { Install, Data })
		{
			var found = Resolve(picked);
			Assert.Equal(Install, found.ServerRoot);
			Assert.Equal(Path.Combine(Data, "db", "config", "game"), found.PlayerGameConfigDir);
		}
	}

	[Fact]
	public void LeftoverOldInstallBesideALivePackUsesThePacksDatabase()
	{
		Launcher(Install);
		World(Install, "l2ed_old");
		var live = Pack(Server, "1.1.346", "l2ed_my_world_1");

		var found = Resolve(Install);

		Assert.Equal(live, found.ServerRoot);
		Assert.Equal("l2ed_my_world_1", WorldDatabase.FromServerFolder(found).DatabaseName);
	}

	[Fact]
	public void MissingPackFallsBackToTheInstallAsTheLauncherDoes()
	{
		Launcher(Install);
		World(Install, "l2ed_old");
		Point(Server, "1.1.999");

		Assert.Equal(Install, Resolve(Install).ServerRoot);
	}

	[Fact]
	public void MissingPackWithNoInstallSaysWhichVersionIsMissing()
	{
		Point(Server, "1.1.999");

		var found = Resolve(Server);

		Assert.False(found.HasServer);
		Assert.Contains("1.1.999", found.Problem);
	}

	[Fact]
	public void AnUpdateMovesASavedPickToTheNewWorld()
	{
		Launcher(Install);
		var old = Pack(Server, "1.1.345");
		var saved = Resolve(old);
		Assert.False(saved.HasMoved);

		var live = Pack(Server, "1.1.346");

		Assert.True(saved.HasMoved);
		Assert.Equal(live, Resolve(old).ServerRoot);
		var movedAside = Path.Combine(Server, "packs", "backups", "1.1.345");
		Assert.Equal(live, Resolve(movedAside).ServerRoot);
	}

	[Fact]
	public void APlainServerFolderIsLeftAlone()
	{
		var folder = World(At("dev", "server"), "l2ed_dev");
		Pack(Server, "1.1.346");

		var found = Resolve(folder);

		Assert.Equal(folder, found.ServerRoot);
		Assert.Equal(At("dev", "L2Everdream-data"), found.DataRoot);
	}

	[Fact]
	public async Task ARefusedConnectionNamesTheAddressAndDatabaseButNotThePassword()
	{
		var database = new WorldDatabase(WorldDatabase.BuildConnectionString("jdbc:mariadb://127.0.0.1:1/l2ed_my_world_1", "root", "s3cretpw"));

		var error = await Assert.ThrowsAsync<WorldDatabaseException>(() => database.ListPlayerCharactersAsync());

		Assert.Contains("127.0.0.1:1", error.Message);
		Assert.Contains("l2ed_my_world_1", error.Message);
		Assert.DoesNotContain("s3cretpw", error.Message);
	}

	private static ShopDefinition Shop() => new(
		60000, 30001, "Shop Keeper", "General Shop", true,
		[ShopPage.Buying("Weapons", [new ShopItem(1001, 500)])],
		[new ShopPlacement(new Gatekeeper("Giran", 30080, "Clarissa", 83396, 147904, -3404, 16384), Enabled: true)]);

	/// <summary>The launcher copies added datapack files into its overrides folder and lays them over every new pack.</summary>
	[Fact]
	public void RemovingAShopAlsoRemovesTheCopyTheLauncherWouldLayBack()
	{
		var world = At("w");
		var overrides = At("data", "datapack", "overrides");
		var relative = ShopFiles.Build(Shop())[0].RelativePath;
		var backup = new BackupSession(At("backups"), DateTime.Now, BackupKind.Settings, "t");
		ShopInstaller.Install(world, Shop(), backup);
		Write(Path.Combine(overrides, relative), "copy");
		Write(Path.Combine(overrides, "html", "mine.htm"), "not ours");

		ShopInstaller.Remove(world, Shop(), backup, overrides);

		Assert.False(File.Exists(Path.Combine(overrides, relative)));
		Assert.True(File.Exists(Path.Combine(overrides, "html", "mine.htm")));
	}

	[Fact]
	public void AFileInAWorldVersionNoLongerLiveIsKnownAsSuch()
	{
		Launcher(Install);
		var old = Pack(Server, "1.1.345");
		var live = Pack(Server, "1.1.346");
		var found = Resolve(Install);

		Assert.True(found.IsRetiredWorldFile(Path.Combine(old, "game", "config", "Rates.ini")));
		Assert.True(found.IsRetiredWorldFile(Path.Combine(Server, "packs", "backups", "1.1.344", "game", "config", "Rates.ini")));
		Assert.False(found.IsRetiredWorldFile(Path.Combine(live, "game", "config", "Rates.ini")));
		Assert.False(found.IsRetiredWorldFile(Path.Combine(Data, "db", "config", "game", "Rates.ini")));
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern bool CreateHardLink(string fileName, string existingFileName, IntPtr attributes);

	[Fact]
	public void InstallingAShopNeverWritesThroughAHardLink()
	{
		var world = At("w");
		var shop = Shop();
		var file = ShopFiles.Build(shop)[0];
		var path = Path.Combine(world, "game", "data", file.RelativePath);
		var stored = At("store", "blob");
		Write(stored, "stored");
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		Assert.True(CreateHardLink(path, stored, IntPtr.Zero));

		ShopInstaller.Install(world, shop, new BackupSession(At("backups"), DateTime.Now, BackupKind.Settings, "t"));

		Assert.Equal("stored", File.ReadAllText(stored));
		Assert.Equal(file.Content, File.ReadAllText(path));
	}
}
