using CompanyLedger.Game;
using CompanyLedger.UI;

namespace CompanyLedger;

public sealed class Plugin : IDalamudPlugin
{
    private const string PrimaryCommand = "/cledger";
    private const string AliasCommand = "/companyledger";

    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly ICommandManager _commandManager;
    private readonly IChatGui _chatGui;
    private readonly Configuration _configuration;
    private readonly HttpClient _httpClient;
    private readonly MultiFcLedgerManager _ledgerManager;
    private readonly TrackerService _tracker;
    private readonly WindowSystem _windowSystem = new("CompanyLedger");
    private readonly MainWindow _mainWindow;

    public Plugin(
        IDalamudPluginInterface pluginInterface,
        ICommandManager commandManager,
        IDataManager dataManager,
        IFramework framework,
        IPlayerState playerState,
        IClientState clientState,
        IChatGui chatGui,
        IPluginLog log)
    {
        _pluginInterface = pluginInterface;
        _commandManager = commandManager;
        _chatGui = chatGui;

        _configuration = _pluginInterface.GetPluginConfig() as Configuration ?? new Configuration();
        if (!Enum.IsDefined(_configuration.SyncMode))
            _configuration.SyncMode = StorageMode.StandaloneLocal;
        _configuration.MigrateToV3();

        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        var serverClient = new ServerSyncClient(_httpClient);
        _ledgerManager = new MultiFcLedgerManager(_pluginInterface.ConfigDirectory.FullName);

        var chestReader = new CompanyChestReader();
        var subReader = new WorkshopSubmersibleReader(dataManager);
        _tracker = new TrackerService(
            _pluginInterface,
            framework,
            playerState,
            clientState,
            log,
            _configuration,
            chestReader,
            subReader,
            serverClient,
            _ledgerManager);

        _mainWindow = new MainWindow(
            _pluginInterface,
            _configuration,
            _tracker,
            serverClient,
            _ledgerManager);
        _windowSystem.AddWindow(_mainWindow);

        _pluginInterface.UiBuilder.Draw += _windowSystem.Draw;
        _pluginInterface.UiBuilder.OpenMainUi += ToggleMainWindow;
        _pluginInterface.UiBuilder.OpenConfigUi += OpenMainWindow;

        _commandManager.AddHandler(PrimaryCommand, new CommandInfo(OnCommand)
        {
            HelpMessage = "Toggle the CompanyLedger FC Finance & Submersibles window (`/cledger gil` prints Chest Gil).",
        });
        _commandManager.AddHandler(AliasCommand, new CommandInfo(OnCommand)
        {
            HelpMessage = "Toggle the CompanyLedger window.",
        });
    }

    private void OnCommand(string command, string args)
    {
        var trimmed = (args ?? string.Empty).Trim().ToLowerInvariant();
        if (trimmed == "gil")
        {
            _tracker.RefreshNow();
            var chest = _tracker.ActiveProfile.LastChest ?? _configuration.LastChest;
            if (chest is null)
            {
                _chatGui.Print("[CompanyLedger] Open the Company Chest once to load your FC Chest Gil.");
            }
            else
            {
                _chatGui.Print(
                    $"[CompanyLedger] Chest Gil: {chest.Gil:N0} | MRM: {chest.TotalMrm:N0} ({chest.FullRepairCyclesLeft} repairs) | Ceruleum: {chest.TotalCeruleum:N0}");
            }
            return;
        }

        ToggleMainWindow();
    }

    private void ToggleMainWindow() => _mainWindow.Toggle();

    private void OpenMainWindow() => _mainWindow.IsOpen = true;

    public void Dispose()
    {
        _pluginInterface.UiBuilder.Draw -= _windowSystem.Draw;
        _pluginInterface.UiBuilder.OpenMainUi -= ToggleMainWindow;
        _pluginInterface.UiBuilder.OpenConfigUi -= OpenMainWindow;

        _commandManager.RemoveHandler(PrimaryCommand);
        _commandManager.RemoveHandler(AliasCommand);

        _windowSystem.RemoveAllWindows();
        _tracker.Dispose();
        _httpClient.Dispose();
    }
}
