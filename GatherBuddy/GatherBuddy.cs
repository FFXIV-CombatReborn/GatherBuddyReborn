using Dalamud.Game;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using GatherBuddy.Alarms;
using GatherBuddy.AutoGather.Lists;
using GatherBuddy.Config;
using GatherBuddy.Config.Settings;
using GatherBuddy.Crafting;
using GatherBuddy.CustomInfo;
using GatherBuddy.FishTimer;
using GatherBuddy.GatherHelper;
using GatherBuddy.Gui;
using GatherBuddy.Localization;
using GatherBuddy.Marketboard;
using GatherBuddy.Plugin;
using GatherBuddy.SeFunctions;
using GatherBuddy.Spearfishing;
using GatherBuddy.Weather;
using RebornMaterial;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using SigScannerWrapper = GatherBuddy.SeFunctions.SigScannerWrapper;

namespace GatherBuddy;

public partial class GatherBuddy : IDalamudPlugin
{
    public const string InternalName = "GatherBuddyReborn";

    public static string Name
        => InternalName;

    internal static readonly string Version = typeof(GatherBuddy).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";

    public static Configuration Config { get; private set; } = null!;
    public static ConfigStore ConfigStore { get; private set; } = null!;
    public static GameData GameData { get; private set; } = null!;
    public static Logger Log { get; private set; } = null!;
    public static ClientLanguage Language { get; private set; } = ClientLanguage.English;
    public static SeTime Time { get; private set; } = null!;
#if DEBUG
    public static bool DebugMode { get; private set; } = true;
#else
    public static bool DebugMode { get; private set; } = false;
#endif

    public static readonly HttpClient HttpClient = new()
    {
        Timeout = TimeSpan.FromMilliseconds(1500),
    };

    public static WeatherManager WeatherManager { get; private set; } = null!;
    public static UptimeManager UptimeManager { get; private set; } = null!;
    public static FishLog FishLog { get; private set; } = null!;
    public static EventFramework EventFramework { get; private set; } = null!;
    public static CurrentBait CurrentBait { get; private set; } = null!;
    public static SeTugType TugType { get; private set; } = null!;
    public static WaymarkManager WaymarkManager { get; private set; } = null!;
    public static AutoGather.AutoGather AutoGather { get; private set; } = null!;
    public static AutoHookIntegration.BiteTimerService BiteTimerService { get; private set; } = null!;
    public static AutoGather.Collectables.CollectableManager CollectableManager { get; private set; } = null!;
    public static Crafting.CraftingListManager CraftingListManager { get; private set; } = null!;
    public static Crafting.RaphaelSolveCoordinator RaphaelSolveCoordinator { get; private set; } = null!;
    public static Crafting.RecipeBrowserSettings RecipeBrowserSettings { get; private set; } = null!;
    public static Gui.CraftingStatusWindow? CraftingStatusWindow { get; private set; }
    public static Gui.VulcanWindow? VulcanWindow { get; private set; }
    public static Gui.CraftingMaterialsWindow? CraftingMaterialsWindow { get; private set; }
    public static Gui.VulcanGatherPanel? VulcanGatherPanel { get; private set; }
    public static Interface? MainInterface { get; private set; }

    public static AutoGatherListsManager? GatherListsManager { get; private set; }
    public static GatherHelper.GatherWindowManager? GatherPresetsManager { get; private set; }
    public static Gui.CraftingTreeWindow? CraftingTreeWindow { get; private set; }
    public static Gui.VendorBuyListWindow? VendorBuyListWindow { get; private set; }
    public static Gui.CollectablesWindow? CollectablesWindow { get; private set; }
    public static RebornUI.HostedPanelWindow? RecipeCraftSettingsWindow { get; private set; }
    public static RebornUI.HostedPanelWindow? CraftingListDefaultsWindow { get; private set; }
    public static RebornUI.HostedPanelWindow? TeamCraftImportWindow { get; private set; }
    public static RebornUI.HostedPanelWindow? VendorTeamCraftImportWindow { get; private set; }
    internal static Gui.NativeItemTooltipBridge? NativeItemTooltipBridge { get; private set; }
    public static MarketboardService? MarketboardService { get; private set; }
    public static Vulcan.Vendors.VendorNavigator VendorNavigator { get; private set; } = null!;
    public static Vulcan.Vendors.VendorPurchaseManager VendorPurchaseManager { get; private set; } = null!;
    public static Vulcan.Vendors.VendorBuyListManager VendorBuyListManager { get; private set; } = null!;
    public static Executor? PluginExecutor { get; private set; }
    public static Gui.GcSupplyOverlay? GcSupplyOverlay { get; private set; }
    public static Gui.NodeMarkerOverlay? NodeMarkerOverlay { get; private set; }

    internal readonly GatherGroup.GatherGroupManager GatherGroupManager;
    internal readonly LocationManager LocationManager;
    internal readonly AlarmManager AlarmManager;
    internal readonly GatherWindowManager GatherWindowManager;
    internal readonly AutoGatherListsManager AutoGatherListsManager;
    internal readonly WindowSystem WindowSystem;
    private readonly M3WindowAppearanceStore _windowAppearance = new();
    internal readonly Interface Interface;
    internal readonly Executor Executor;
    internal readonly ContextMenu ContextMenu;
    internal readonly FishRecorder FishRecorder;
    internal VulcanWindow? _vulcanWindow;
    internal Gui.CraftingStatusWindow? _craftingStatusWindow;
    internal Gui.CraftingMaterialsWindow? _craftingMaterialsWindow;
    internal Gui.VulcanGatherPanel? _vulcanGatherPanel;
    internal Gui.CraftingTreeWindow? _craftingTreeWindow;
    internal Gui.VendorBuyListWindow? _vendorBuyListWindow;
    internal Gui.CollectablesWindow? _collectablesWindow;

    internal readonly GatherBuddyIpc Ipc;
    internal readonly AutomationIpc AutomationIpc;
    internal readonly ConfigIpc ConfigIpc;
    //    internal readonly WotsitIpc Wotsit;

    public GatherBuddy(IDalamudPluginInterface pluginInterface)
    {
        try
        {
            Dalamud.Initialize(pluginInterface);
            Icons.Init(Dalamud.Textures);
            Log = new Logger(InternalName);
            Backup.CreateAutomaticBackup(Log, pluginInterface.ConfigDirectory, GatherBuddyBackupFiles());
            ConfigStore = ConfigStore.Load(pluginInterface.ConfigFile);
            Config = ConfigStore.Config;
            RebornUI.MaterialUI.Initialize(pluginInterface, Config);
            Language = Dalamud.ClientState.ClientLanguage;
            Loc.Update(pluginInterface, Config.UiLanguage);
            GameData = new GameData(Dalamud.GameData, Log, WorldData.WorldLocationsByNodeId, "fish_overrides.json");
            Time = new SeTime();

            WaymarkManager = new WaymarkManager();

            WeatherManager = new WeatherManager(GameData);
            UptimeManager = new UptimeManager(GameData);
            var sigScannerWrapper = new SigScannerWrapper(Dalamud.Interop);
            try
            { FishLog = new FishLog(sigScannerWrapper, Dalamud.GameData); }
            catch (Exception e) { Log.Warning($"Failed to initialize FishLog: {e.Message}"); FishLog = null!; }
            EventFramework = new EventFramework();
            CurrentBait = new CurrentBait();
            try
            { TugType = new SeTugType(sigScannerWrapper); }
            catch (Exception e) { Log.Warning($"Failed to initialize TugType: {e.Message}"); TugType = null!; }
            Executor = new Executor(this);
            PluginExecutor = Executor;
            ContextMenu = new ContextMenu(this, Dalamud.ContextMenu, Executor);
            GatherGroupManager = GatherGroup.GatherGroupManager.Load();
            LocationManager = LocationManager.Load();
            AlarmManager = AlarmManager.Load();
            AutoGatherListsManager = AutoGatherListsManager.Load();
            GatherListsManager = AutoGatherListsManager;
            GatherWindowManager = GatherWindowManager.Load(AlarmManager);
            GatherPresetsManager = GatherWindowManager;
            AlarmManager.ForceEnable();
            CraftingListManager = new Crafting.CraftingListManager();
            MarketboardService = new MarketboardService();
            RaphaelSolveCoordinator = new Crafting.RaphaelSolveCoordinator(Config.RaphaelSolverConfig);
            RecipeBrowserSettings = new Crafting.RecipeBrowserSettings();
            RecipeBrowserSettings.Load();
            VendorNavigator = new Vulcan.Vendors.VendorNavigator();
            VendorPurchaseManager = new Vulcan.Vendors.VendorPurchaseManager();
            VendorBuyListManager = new Vulcan.Vendors.VendorBuyListManager();
            CraftingGameInterop.Initialize();
            CraftingGatherBridge.Initialize(this);
            CraftingGameInterop.CraftFinished += (recipe, cancelled) => CraftingGatherBridge.OnCraftFinished(recipe, cancelled);

            Task.Run(() =>
            {
                try
                {
                    Crafting.RepairNPCHelper.PopulateRepairNPCs();
                }
                catch (Exception ex)
                {
                    Log.Error($"Failed to populate repair NPCs: {ex.Message}");
                }
            });

            InitializeCommands();

            FishRecorder = new FishRecorder(Dalamud.Interop);
            FishRecorder.Enable();
            BiteTimerService = new AutoHookIntegration.BiteTimerService(pluginInterface.ConfigDirectory.FullName);
            AutoGather = new AutoGather.AutoGather(this);
            CollectableManager = new AutoGather.Collectables.CollectableManager(Dalamud.Framework, Dalamud.Conditions, Config);
            global::GatherBuddy.AutoGather.Collectables.CollectableInventoryHelper.InitializeAsync();
            CraftingGatherBridge.BindCollectableManager(CollectableManager);
            WindowSystem = new WindowSystem(Name);
            Interface = new Interface(this);
            MainInterface = Interface;
            _vulcanWindow = new VulcanWindow();
            VulcanWindow = _vulcanWindow;
            _craftingStatusWindow = new Gui.CraftingStatusWindow();
            CraftingStatusWindow = _craftingStatusWindow;
            _craftingMaterialsWindow = new Gui.CraftingMaterialsWindow();
            CraftingMaterialsWindow = _craftingMaterialsWindow;
            _vulcanGatherPanel = new Gui.VulcanGatherPanel();
            VulcanGatherPanel = _vulcanGatherPanel;
            _craftingTreeWindow = new Gui.CraftingTreeWindow();
            CraftingTreeWindow = _craftingTreeWindow;
            _vendorBuyListWindow = new Gui.VendorBuyListWindow();
            VendorBuyListWindow = _vendorBuyListWindow;
            _collectablesWindow = new Gui.CollectablesWindow();
            CollectablesWindow = _collectablesWindow;
            RecipeCraftSettingsWindow = Gui.RecipeCraftSettingsPopup.CreateWindow();
            CraftingListDefaultsWindow = Gui.CraftingListConsumablesPopup.CreateWindow();
            TeamCraftImportWindow = Gui.VulcanWindow.CreateTeamCraftImportWindow();
            VendorTeamCraftImportWindow = Gui.VendorBuyListWindow.CreateTeamCraftImportWindow();
            NativeItemTooltipBridge = new Gui.NativeItemTooltipBridge();
            WindowSystem.AddWindow(Interface);
            WindowSystem.AddWindow(new GatherWindow(this));
            WindowSystem.AddWindow(new GatherWindowMinimal(this));
            WindowSystem.AddWindow(new FishTimerWindow(FishRecorder));
            WindowSystem.AddWindow(new SpearfishingHelper(GameData));
            WindowSystem.AddWindow(_vulcanWindow);
            WindowSystem.AddWindow(_craftingStatusWindow);
            WindowSystem.AddWindow(_craftingMaterialsWindow);
            WindowSystem.AddWindow(_craftingTreeWindow);
            WindowSystem.AddWindow(_vendorBuyListWindow);
            WindowSystem.AddWindow(_collectablesWindow);
            WindowSystem.AddWindow(RecipeCraftSettingsWindow);
            WindowSystem.AddWindow(CraftingListDefaultsWindow);
            WindowSystem.AddWindow(TeamCraftImportWindow);
            WindowSystem.AddWindow(VendorTeamCraftImportWindow);
            M3Gamepad.EnableInputBlocking();
            NodeMarkerOverlay = new Gui.NodeMarkerOverlay();
            GcSupplyOverlay = new Gui.GcSupplyOverlay();
            if (Config.EnableGcSupplyOverlay)
            {
                GcSupplyOverlay.Enable();
            }

            ConfigStore.Changed += OnConfigChanged;
            pluginInterface.ActivePluginsChanged += OnActivePluginsChanged;
            pluginInterface.LanguageChanged += OnDalamudLanguageChanged;
            Dalamud.PluginInterface.UiBuilder.Draw += DrawUi;
            Dalamud.PluginInterface.UiBuilder.OpenConfigUi += Interface.OpenSettings;
            Dalamud.PluginInterface.UiBuilder.OpenMainUi += Interface.Toggle;
            Dalamud.Framework.Update += Update;

            Ipc = new GatherBuddyIpc(this);
            AutomationIpc = new AutomationIpc(this);
            ConfigIpc = new ConfigIpc(ConfigStore);
            CheckForOGGB();
            //Wotsit = new WotsitIpc();
        }
        catch
        {
            ((IDisposable)this).Dispose();
            throw;
        }
    }

    private void DrawUi()
    {
        RebornUI.MaterialUI.BeginFrame();
        NativeItemTooltipBridge?.BeginImGuiFrame();
        try
        {
            _windowAppearance.Update(WindowSystem, Config.WindowOpacities, Config.WindowBlurs, static () => Config.Save());
            WindowSystem.Draw();
            ConfigStore.UiItemActive = global::Dalamud.Bindings.ImGui.ImGui.IsAnyItemActive();

            GcSupplyOverlay?.Draw();
            NodeMarkerOverlay?.Draw();
        }
        finally
        {
            NativeItemTooltipBridge?.EndImGuiFrame();
        }
    }

    private static void CheckForOGGB()
    {
        var plugins = Dalamud.PluginInterface.InstalledPlugins;
        foreach (var plugin in plugins)
        {
            if (plugin.Name == "GatherBuddy" && plugin.IsLoaded)
            {
                Log.Error("First Party GatherBuddy detected. Please uninstall it to use this version.");
                Communicator.PrintError(
                    "[GatherBuddy Reborn] The original GatherBuddy plugin is installed. Please uninstall it and restart your game to use GatherBuddy Reborn.");
                break;
            }
        }
    }

    private static void OnDalamudLanguageChanged(string langCode)
        => Loc.Update(Dalamud.PluginInterface, Config.UiLanguage);

    private static void OnActivePluginsChanged(IActivePluginsChangedEventArgs args)
    {
        Utility.ReflectionHelpers.InvalidatePluginLoadedCache();
        if (args.Kind is not PluginListInvalidationKind.Unloaded)
        {
            return;
        }

        foreach (var name in args.AffectedInternalNames)
        {
            ConfigStore?.ClearTemporary(name);
        }
    }

    private int _lastObjectsLength = -1;
    private long _lastObjectsScanTick;

    private unsafe void Update(IFramework framework)
    {
        ConfigStore.Update();
        if (!Dalamud.ClientState.IsLoggedIn || Plugin.Functions.BetweenAreas())
        {
            _lastObjectsLength = -1;
        }
        else
        {
            var length = Dalamud.Objects.Length;
            var nowTick = Environment.TickCount64;
            var elapsedMs = nowTick - _lastObjectsScanTick;
            if (_lastObjectsLength < 0 || (length != _lastObjectsLength && elapsedMs >= 1000) || elapsedMs >= 5000)
            {
                _lastObjectsLength = length;
                _lastObjectsScanTick = nowTick;

                foreach (var obj in Dalamud.Objects)
                {
                    if (obj.ObjectKind == ObjectKind.GatheringPoint)
                    {
                        WorldData.AddLocation(obj.BaseId, obj.Position);
                    }
                    else if (obj is IPlayerCharacter player)
                    {
                        var character = (FFXIVClientStructs.FFXIV.Client.Game.Character.Character*)player.Address;
                        if (character == null)
                        {
                            continue;
                        }

                        if (character->Mode == FFXIVClientStructs.FFXIV.Client.Game.Character.CharacterModes.Gathering
                            && character->MoveController.MovementState != FFXIVClientStructs.FFXIV.Client.Game.Character.MovementStateOptions.Flying)
                        {
                            var target = player.TargetObject;
                            if (target != null && target.ObjectKind == ObjectKind.GatheringPoint)
                            {
                                AutoOffsets.AddOffset(target.BaseId, target.Position, player.Position);
                            }
                        }
                    }
                }
            }
        }

        try
        {
            CraftingGameInterop.Update();
            CraftingGatherBridge.Update();
            VendorNavigator.Update();
            VendorPurchaseManager.Update();
            VendorBuyListManager.Update();
        }
        catch (Exception e)
        {
            Log.Error($"Error while running crafting update: {e}");
        }

        try
        {
            AutoGather.DoAutoGather();
        }
        catch (Exception e)
        {
            Log.Error($"Error while running auto gather: {e}");
        }
    }

    void IDisposable.Dispose()
    {
        if (CraftingGatherBridge.IsGatherOnlySessionActive)
        {
            try
            {
                CraftingGatherBridge.DisableGatherOnly();
                Config?.Save();
            }
            catch (Exception e)
            {
                Log?.Warning($"Failed to end gather-only session on unload: {e.Message}");
            }
        }

        if (Config != null && WindowSystem != null)
        {
            _windowAppearance.Flush(WindowSystem, Config.WindowOpacities, Config.WindowBlurs, static () => Config.Save());
        }

        MarketboardService?.Dispose();
        RaphaelSolveCoordinator?.Save();
        AutoGather?.Dispose();
        AutomationIpc?.Dispose();
        ConfigIpc?.Dispose();
        Ipc?.Dispose();
        Dalamud.Framework?.Update -= Update;

        if (WindowSystem != null)
        {
            Dalamud.PluginInterface.ActivePluginsChanged -= OnActivePluginsChanged;
            Dalamud.PluginInterface.LanguageChanged -= OnDalamudLanguageChanged;
            Dalamud.PluginInterface.UiBuilder.Draw -= DrawUi;
        }

        if (Interface != null)
        {
            Dalamud.PluginInterface.UiBuilder.OpenConfigUi -= Interface.OpenSettings;
            Dalamud.PluginInterface.UiBuilder.OpenMainUi -= Interface.Toggle;
        }
        CraftingGameInterop.Dispose();
        FishRecorder?.Dispose();
        ContextMenu?.Dispose();
        UptimeManager?.Dispose();
        CollectableManager?.Dispose();
        VendorBuyListManager?.Dispose();
        VendorPurchaseManager?.Dispose();
        NativeItemTooltipBridge?.Dispose();
        Loc.Reset();
        NativeItemTooltipBridge = null;
        GcSupplyOverlay?.Dispose();
        GcSupplyOverlay = null;
        NodeMarkerOverlay?.Dispose();
        NodeMarkerOverlay = null;
        PluginExecutor = null;
        VulcanGatherPanel = null;
        MainInterface = null;
        GatherListsManager = null;
        GatherPresetsManager = null;
        //Wotsit?.Dispose();
        Interface?.Dispose();
        WindowSystem?.RemoveAllWindows();
        RebornUI.MaterialUI.Dispose();
        DisposeCommands();
        Time?.Dispose();
        HttpClient?.Dispose();
        EzIPC.Dispose();
        if (ConfigStore != null)
        {
            ConfigStore.Changed -= OnConfigChanged;
            ConfigStore.Dispose();
        }

        GC.SuppressFinalize(this);
    }

    // Collect all relevant files for GatherBuddy configuration
    private static List<FileInfo> GatherBuddyBackupFiles()
    {
        var list = Directory.Exists(Dalamud.PluginInterface.GetPluginConfigDirectory())
            ? new List<FileInfo>(Dalamud.PluginInterface.ConfigDirectory.EnumerateFiles("*.*"))
            : [];
        list.Add(Dalamud.PluginInterface.ConfigFile);
        return list;
    }
}
