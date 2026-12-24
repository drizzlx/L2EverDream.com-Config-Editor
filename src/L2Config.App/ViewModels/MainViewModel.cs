using System.IO;
using System.Windows.Threading;
using L2Config.App.Infrastructure;
using L2Config.Core.Backups;
using L2Config.Core.Catalog;
using L2Config.Core.Characters;
using L2Config.Core.Rates;
using L2Config.Core.Skills;
using L2Config.Core.Storage;

namespace L2Config.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
	private readonly SettingsCatalog _catalog;
	private readonly AppSettings _appSettings;
	private readonly IDialogs _dialogs;
	private readonly DispatcherTimer _statusTimer;
	private SettingsStore? _store;
	private object _selectedTab;
	private bool _worldRunning;
	private bool _clientRunning;
	private string? _statusMessage;
	private string? _lastBackupFolder;
	private int _gameServerPort = 7777;

	public MainViewModel(SettingsCatalog catalog, CustomConfigReport? customConfig, AppSettings appSettings, IDialogs dialogs)
	{
		_catalog = catalog;
		_appSettings = appSettings;
		_dialogs = dialogs;

		ServerTab = new TabViewModel("server", catalog, () => ShowAdvanced, () => ChooseFolder(isServer: true));
		ClientTab = new TabViewModel("client", catalog, () => ShowAdvanced, () => ChooseFolder(isServer: false));
		CustomTab = customConfig is null ? null : new CustomConfigViewModel(customConfig, ShowSetting);
		RatesTab = new RatesViewModel(() => ServerTab.Settings, () => _store?.Locations, ShowSetting, OnSettingChanged,
			() => SelectedTab = DropsTab!);
		DropsTab = new DropsViewModel(RatesTab, () => ServerTab.Settings, () => _store?.Locations, LoadMonstersAsync,
			() => SelectedTab = RatesTab);
		CharactersTab = new CharactersViewModel(BuildServerFacts, dialogs, ShowSetting);
		ShopsTab = new ShopsViewModel(() => _store?.Locations, () => ServerTab.Settings, appSettings, dialogs, ShowSetting);
		var fullBackups = new FullBackupsViewModel(catalog, appSettings, () => _store?.Locations, ReadRestoreConditionsAsync, dialogs, () => Reload());
		BackupsTab = new BackupsViewModel(ReadRestoreConditionsAsync, CharactersTab, fullBackups, dialogs, () => Reload());
		_selectedTab = TabFor(appSettings.LastTab);

		SaveCommand = new RelayCommand(Save, () => PendingCount > 0);
		DiscardCommand = new RelayCommand(Discard, () => PendingCount > 0);
		OpenBackupsCommand = new RelayCommand(() => SelectedTab = BackupsTab);
		SelectTabCommand = new RelayCommand(p => SelectedTab = TabFor(p as string));

		Reload();
		RefreshTabData(_selectedTab);

		_statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
		_statusTimer.Tick += async (_, _) => await RefreshRuntimeStatusAsync();
		_statusTimer.Start();
		_ = RefreshRuntimeStatusAsync();
	}

	public TabViewModel ServerTab { get; }
	public TabViewModel ClientTab { get; }
	public CustomConfigViewModel? CustomTab { get; }
	public bool HasCustomTab => CustomTab is not null;
	public RatesViewModel RatesTab { get; }
	public DropsViewModel DropsTab { get; }
	public CharactersViewModel CharactersTab { get; }
	public ShopsViewModel ShopsTab { get; }
	public BackupsViewModel BackupsTab { get; }

	/// <summary>A <see cref="TabViewModel"/> (Server, Client), the <see cref="CustomConfigViewModel"/> or the <see cref="CharactersViewModel"/>.</summary>
	public object SelectedTab
	{
		get => _selectedTab;
		set
		{
			if (Set(ref _selectedTab, value))
			{
				FollowWorld();
				OnPropertyChanged(nameof(IsServerTab));
				OnPropertyChanged(nameof(IsClientTab));
				OnPropertyChanged(nameof(IsRatesTab));
				OnPropertyChanged(nameof(IsDropsTab));
				OnPropertyChanged(nameof(IsCustomTab));
				OnPropertyChanged(nameof(IsCharactersTab));
				OnPropertyChanged(nameof(IsShopsTab));
				OnPropertyChanged(nameof(IsBackupsTab));
				_appSettings.LastTab = value switch
				{
					TabViewModel tab => tab.Scope,
					RatesViewModel => "rates",
					DropsViewModel => "drops",
					CharactersViewModel => "characters",
					ShopsViewModel => "shops",
					BackupsViewModel => "backups",
					_ => "custom",
				};
				_appSettings.Save();
				RefreshTabData(value);
			}
		}
	}

	public bool IsServerTab => SelectedTab == ServerTab;
	public bool IsClientTab => SelectedTab == ClientTab;
	public bool IsRatesTab => SelectedTab == RatesTab;
	public bool IsDropsTab => SelectedTab == DropsTab;
	public bool IsCustomTab => CustomTab is not null && SelectedTab == CustomTab;
	public bool IsCharactersTab => SelectedTab == CharactersTab;
	public bool IsShopsTab => SelectedTab == ShopsTab;
	public bool IsBackupsTab => SelectedTab == BackupsTab;

	private object TabFor(string? name) => name switch
	{
		"client" => ClientTab,
		"rates" => RatesTab,
		"drops" => DropsTab,
		"custom" when CustomTab is not null => CustomTab,
		"characters" => CharactersTab,
		"shops" => ShopsTab,
		"backups" => BackupsTab,
		_ => ServerTab,
	};

	/// <summary>An update moves the live world to another folder; read it again, keeping unsaved edits.</summary>
	private bool FollowWorld()
	{
		if (_store?.Locations.HasMoved != true)
		{
			return false;
		}
		CharactersTab.CloseInventoryCommand.Execute(null);
		Reload(ServerTab, ClientTab);
		RefreshTabData(_selectedTab);
		StatusMessage = "Your world has moved (usually an update). Reading it from its new folder.";
		return true;
	}

	private void RefreshTabData(object tab)
	{
		if (tab == RatesTab)
		{
			RatesTab.Reset();
		}
		else if (tab == DropsTab)
		{
			_ = DropsTab.LoadAsync();
		}
		else if (tab == ShopsTab)
		{
			_ = ShopsTab.LoadAsync();
		}
		else if (tab == CharactersTab)
		{
			_ = CharactersTab.RefreshAsync();
		}
		else if (tab == BackupsTab)
		{
			_ = BackupsTab.RefreshAsync();
		}
	}

	/// <summary>Everything the Characters tab needs from the chosen server's settings, or null without a server folder.</summary>
	private ServerFacts? BuildServerFacts()
	{
		FollowWorld();
		if (_store is not { Locations.HasServer: true } store)
		{
			return null;
		}
		int Slots(string key, int fallback) => int.TryParse(ReadServerValue(key), out var n) && n > 0 ? n : fallback;
		var delivery = _catalog.Settings.FirstOrDefault(s => s.Target == SettingTargets.ServerGame && s.Key == "CustomMailManagerEnabled");
		var deliveryValue = delivery is null ? null : store.GetValue(delivery);
		return new ServerFacts(
			store.Locations,
			new InventoryLimits(Slots("MaximumSlotsForNoDwarf", 80), Slots("MaximumSlotsForDwarf", 100), Slots("MaximumSlotsForGMPlayer", 250),
				ReadGameMasterLevels(store.Locations)),
			ReadMaxAdena(),
			deliveryValue is null ? null : SettingValues.IsTrue(deliveryValue),
			int.TryParse(ReadServerValue("DatabaseQueryDelay"), out var delay) && delay > 0 ? delay : 30,
			delivery?.Id,
			EnchantRules.MaxInGame(store.Locations.ServerRoot));
	}

	/// <summary>Access levels marked isGM="true" in AccessLevels.xml (they get the Game Master inventory limit).</summary>
	private static IReadOnlySet<int> ReadGameMasterLevels(L2Locations locations)
	{
		var path = Path.Combine(locations.GameConfigDir, "AccessLevels.xml");
		var levels = new HashSet<int>();
		if (File.Exists(path))
		{
			foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(
				File.ReadAllText(path), "<access\\b[^>]*\\blevel=\"(-?\\d+)\"[^>]*\\bisGM=\"true\""))
			{
				levels.Add(int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
			}
		}
		return levels;
	}

	private async Task<RestoreConditions> ReadRestoreConditionsAsync()
	{
		var world = _store is { Locations.HasServer: true } && await RuntimeStatus.IsWorldRunningAsync(_gameServerPort);
		return new RestoreConditions(world, RuntimeStatus.IsClientRunning(), _store?.Locations.ClientSystemDir, BuildServerFacts());
	}

	/// <summary>The server's own adena cap (Player.ini MaxAdena; a negative value means the client's maximum).</summary>
	private long ReadMaxAdena() =>
		long.TryParse(ReadServerValue("MaxAdena"), out var max) && max >= 0 ? max : int.MaxValue;

	/// <summary>Opens a setting in the editor (used by the Custom Config tab).</summary>
	public void ShowSetting(string settingId)
	{
		var setting = ServerTab.Settings.Concat(ClientTab.Settings).FirstOrDefault(s => s.Definition.Id == settingId);
		if (setting is null)
		{
			return;
		}
		var tab = SettingTargets.IsClient(setting.Definition.Target) ? ClientTab : ServerTab;
		if (setting.Definition.Advanced)
		{
			ShowAdvanced = true;
		}
		tab.ChangedOnly = false;
		tab.SearchText = setting.Definition.Key;
		SelectedTab = tab;
	}

	public bool ShowAdvanced
	{
		get => _appSettings.ShowAdvanced;
		set
		{
			if (_appSettings.ShowAdvanced == value)
			{
				return;
			}
			_appSettings.ShowAdvanced = value;
			_appSettings.Save();
			OnPropertyChanged();
			ServerTab.Refresh();
			ClientTab.Refresh();
		}
	}

	public int PendingCount => ServerTab.DirtyCount + ClientTab.DirtyCount;

	public string PendingText => PendingCount switch
	{
		0 => "No unsaved changes",
		1 => "1 unsaved change",
		var n => $"{n} unsaved changes",
	};

	public string? StatusMessage
	{
		get => _statusMessage;
		private set => Set(ref _statusMessage, value);
	}

	public RelayCommand SaveCommand { get; }
	public RelayCommand DiscardCommand { get; }
	public RelayCommand OpenBackupsCommand { get; }
	public RelayCommand SelectTabCommand { get; }

	private void ChooseFolder(bool isServer)
	{
		var tab = isServer ? ServerTab : ClientTab;
		if (tab.DirtyCount > 0 && !_dialogs.Confirm(
				"Unsaved changes",
				$"You have {tab.DirtyCount} unsaved {tab.Title.ToLowerInvariant()} change(s). Choosing another folder discards them.",
				"Discard and choose"))
		{
			return;
		}

		var picked = _dialogs.PickFolder(isServer ? "Choose the L2Everdream server folder" : "Choose the Lineage 2 client folder", tab.FolderPath);
		if (picked is null)
		{
			return;
		}
		if (isServer)
		{
			var found = L2Locations.Resolve(picked, null);
			if (!found.HasServer)
			{
				_dialogs.Notice("That isn't a server folder", $"{picked}\n\n{found.Problem ?? "No world was found from here. Choose your L2Everdream folder, or a server folder with game\\config\\Server.ini inside it."}");
				return;
			}
			_appSettings.ServerFolder = picked;
		}
		else
		{
			if (L2Locations.ResolveClientSystemDir(picked) is null)
			{
				_dialogs.Notice("That isn't a client folder", $"{picked}\n\nA Lineage 2 client has system\\l2.ini inside it. Choose the client folder or its system folder.");
				return;
			}
			_appSettings.ClientFolder = picked;
		}
		_appSettings.Save();
		Reload(isServer ? ClientTab : ServerTab);
	}

	/// <summary>Re-reads every file. Pending edits on <paramref name="keepPendingFor"/> are carried over.</summary>
	private void Reload(params TabViewModel[] keepPendingFor)
	{
		var carried = keepPendingFor.SelectMany(t => t.Settings).Where(s => s.IsDirty).ToDictionary(s => s.Definition.Id, s => s.Value);

		var clientSystem = _appSettings.ClientFolder is { } c ? L2Locations.ResolveClientSystemDir(c) : null;
		var locations = L2Locations.Resolve(_appSettings.ServerFolder, clientSystem);
		var serverRoot = locations.ServerRoot;
		_store = new SettingsStore(_catalog, locations);
		_store.Load();

		ServerTab.FolderPath = serverRoot;
		ServerTab.FolderProblem = serverRoot is null ? null
			: !locations.HasServer ? locations.Problem ?? "This folder no longer contains game\\config\\Server.ini." : null;
		ClientTab.FolderPath = _appSettings.ClientFolder;
		ClientTab.FolderProblem = _appSettings.ClientFolder is null ? null
			: !locations.HasClient ? "This folder no longer contains system\\l2.ini." : null;

		_gameServerPort = int.TryParse(ReadServerValue("GameserverPort"), out var port) ? port : 7777;

		var groupNames = _catalog.Categories.SelectMany(c => c.Groups).ToDictionary(g => g.Id, g => g.Name);
		var server = new List<SettingViewModel>();
		var client = new List<SettingViewModel>();
		foreach (var definition in _catalog.Settings)
		{
			var isClient = SettingTargets.IsClient(definition.Target);
			var hasFolder = isClient ? locations.HasClient : locations.HasServer;
			var file = _store.FileFor(definition);
			var vm = new SettingViewModel(
				definition,
				groupNames[definition.Group],
				hasFolder ? _store.GetValue(definition) : null,
				hasFolder ? file.LoadError : "Choose the folder first.",
				OnSettingChanged);
			if (carried.TryGetValue(definition.Id, out var pending))
			{
				vm.Value = pending;
			}
			(isClient ? client : server).Add(vm);
		}
		var byId = server.Concat(client).ToDictionary(s => s.Definition.Id);
		LinkRelations(byId);
		AttachPageEditors(byId);
		ServerTab.Page = null;
		ServerTab.SetSettings(server);
		ClientTab.SetSettings(client);
		CustomTab?.UpdateCurrentValues(_store, _catalog, locations.HasServer);
		if (IsCharactersTab)
		{
			_ = CharactersTab.RefreshAsync();
		}
		RaisePending();
	}

	/// <summary>Gives every card its "depends on / controls / works with" lines, in both directions.</summary>
	private void LinkRelations(Dictionary<string, SettingViewModel> byId)
	{
		foreach (var setting in byId.Values)
		{
			foreach (var relation in setting.Definition.Relations)
			{
				if (!byId.TryGetValue(relation.Id, out var other))
				{
					continue;
				}
				setting.Relations.Add(new RelationViewModel(relation, other, reverse: false, ShowSetting));
				if (!other.Relations.Any(r => r.Other == setting))
				{
					other.Relations.Add(new RelationViewModel(relation, setting, reverse: true, ShowSetting));
				}
			}
		}
	}

	/// <summary>Settings edited on their own page (the skill durations list), opened from their card while their on/off switch is on.</summary>
	private void AttachPageEditors(Dictionary<string, SettingViewModel> byId)
	{
		foreach (var setting in byId.Values.Where(s => s.Definition.Editor == SettingEditor.SkillDurations))
		{
			var gateId = setting.Definition.Relations.FirstOrDefault(r => r.IsRequirement && r.Value == "true")?.Id;
			var gate = gateId is null ? null : byId.GetValueOrDefault(gateId);
			setting.AttachPageEditor(gate, () => OpenSkillDurations(setting, gate), ShowSetting);
		}
	}

	private (string Root, Task<MonsterCatalog> Load)? _monsters;

	/// <summary>The datapack's monsters and their drops, read once per server folder in the background.</summary>
	private Task<MonsterCatalog> LoadMonstersAsync()
	{
		var root = _store!.Locations.ServerRoot!;
		if (_monsters is not { } cached || cached.Root != root || cached.Load.IsFaulted)
		{
			_monsters = (root, Task.Run(() => MonsterCatalog.LoadFromServer(root)));
		}
		return _monsters.Value.Load;
	}

	private (string Root, Task<SkillCatalog> Load)? _skills;

	/// <summary>The datapack's skills, read once per server folder in the background.</summary>
	private Task<SkillCatalog> LoadSkillsAsync()
	{
		var root = _store!.Locations.ServerRoot!;
		if (_skills is not { } cached || cached.Root != root || cached.Load.IsFaulted)
		{
			_skills = (root, Task.Run(() => SkillCatalog.LoadFromServer(root)));
		}
		return _skills.Value.Load;
	}

	public void OpenSkillDurations(SettingViewModel setting, SettingViewModel? gate)
	{
		var tab = SettingTargets.IsClient(setting.Definition.Target) ? ClientTab : ServerTab;
		tab.Page = new SkillDurationsViewModel(setting, gate, LoadSkillsAsync, () => tab.Page = null, _dialogs, ShowSetting);
		SelectedTab = tab;
	}

	private string? ReadServerValue(string key)
	{
		var definition = _catalog.Settings.FirstOrDefault(s => s.Target == SettingTargets.ServerGame && s.Key == key);
		return definition is null || _store is null ? null : _store.GetValue(definition);
	}

	private void OnSettingChanged()
	{
		ServerTab.UpdateDirtyCount();
		ClientTab.UpdateDirtyCount();
		RaisePending();
	}

	private void RaisePending()
	{
		OnPropertyChanged(nameof(PendingCount));
		OnPropertyChanged(nameof(PendingText));
	}

	private void Save()
	{
		var dirty = ServerTab.Settings.Concat(ClientTab.Settings).Where(s => s.IsDirty).ToList();
		var invalid = dirty.FirstOrDefault(s => s.HasError);
		if (invalid is not null)
		{
			_dialogs.Notice("Check this value", $"{invalid.Name}: {invalid.Error}");
			var invalidTab = SettingTargets.IsClient(invalid.Definition.Target) ? ClientTab : ServerTab;
			invalidTab.SearchText = invalid.Definition.Key;
			SelectedTab = invalidTab;
			return;
		}
		if (_clientRunning && dirty.Any(s => SettingTargets.IsClient(s.Definition.Target)))
		{
			_dialogs.Notice("Close the game first",
				"Lineage 2 is running. The client rewrites its own settings when it closes, which would undo these changes.\n\nClose the game, then press Save again.");
			return;
		}

		try
		{
			var result = _store!.Save(dirty.Select(s => (s.Definition, s.Value)).ToList(), BackupSession.DefaultRoot);
			foreach (var setting in dirty)
			{
				setting.AcceptSaved();
			}
			_lastBackupFolder = result.BackupFolder ?? _lastBackupFolder;
			var files = result.WrittenFiles.Count;
			StatusMessage = $"Saved {dirty.Count} change{(dirty.Count == 1 ? "" : "s")} to {files} file{(files == 1 ? "" : "s")}." +
				(_worldRunning && dirty.Any(s => !SettingTargets.IsClient(s.Definition.Target))
					? " Your world is running — server changes take effect the next time it starts."
					: "");
		}
		catch (WorldMovedException ex)
		{
			FollowWorld();
			_dialogs.Notice("Nothing was saved", ex.Message);
			return;
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or ArgumentException)
		{
			_dialogs.Notice("Nothing was saved", ex.Message);
			Reload();
			return;
		}
		OnSettingChanged();
		ServerTab.Refresh();
		ClientTab.Refresh();
		CustomTab?.UpdateCurrentValues(_store, _catalog, ServerTab.HasFolder);
	}

	private void Discard()
	{
		if (!_dialogs.Confirm("Discard changes", $"Undo all {PendingText.ToLowerInvariant()}?", "Discard"))
		{
			return;
		}
		Reload();
		StatusMessage = "Changes discarded.";
	}

	private async Task RefreshRuntimeStatusAsync()
	{
		FollowWorld();
		_worldRunning = ServerTab.HasFolder && await RuntimeStatus.IsWorldRunningAsync(_gameServerPort);
		_clientRunning = RuntimeStatus.IsClientRunning();
		ServerTab.RuntimeNotice = _worldRunning
			? "Your world is running. Changes you save now take effect the next time the world starts."
			: null;
		ClientTab.RuntimeNotice = _clientRunning
			? "Lineage 2 is open. Close the game before saving client settings — it overwrites them when it exits."
			: null;
	}
}

public interface IDialogs
{
	string? PickFolder(string title, string? initial);
	bool Confirm(string title, string message, string confirmText);
	void Notice(string title, string message);
	void OpenFolder(string path);
}
