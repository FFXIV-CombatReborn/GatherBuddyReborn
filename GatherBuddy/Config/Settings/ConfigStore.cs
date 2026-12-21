using Dalamud.Interface.ImGuiNotification;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace GatherBuddy.Config.Settings;

public sealed class ConfigStore
{
    public const int FormatVersion = 1;
    public const long SaveDelayMs = 250;
    public const long MaxSaveDelayMs = 2000;
    public const string CommandOwner = "command";

    private static readonly List<string> Problems = [];
    private static int _problemCount;

    private readonly ConfigFileWriter _writer;
    private readonly HashSet<ConfigSetting> _stored = [];
    private readonly Dictionary<ConfigSetting, JToken> _lastTokens = [];
    private readonly Dictionary<ConfigSetting, OverrideState> _overrides = [];
    private readonly Dictionary<ConfigNodeInfo, JObject> _unknownValues = [];
    private readonly Dictionary<ConfigNodeInfo, JObject> _nodeExtras = [];
    private readonly Dictionary<ConfigNodeInfo, JObject> _newerNodes = [];
    private readonly JObject _unknownNodes = [];
    private JToken _profiles = new JObject();
    private bool _readOnly;
    private bool _dirty;
    private long _firstChange;
    private long _lastChange;
    private readonly Queue<ConfigSetting> _pendingRaises = [];
    private bool _raising;

    private ConfigStore(string path, Configuration config)
    {
        _writer = new ConfigFileWriter(path);
        Config = config;
    }

    public static ConfigStore? Instance { get; private set; }

    public Configuration Config { get; }

    public bool UiItemActive { get; set; }

    public event Action<ConfigSetting>? Changed;

    public static void Report(string problem)
    {
        GatherBuddy.Log.Warning($"[Config] {problem}");
        lock (Problems)
        {
            Problems.Add(problem);
            Volatile.Write(ref _problemCount, Problems.Count);
        }
    }

    public static ConfigStore Load(FileInfo file)
    {
        ConfigSchema.Build();
        var store = LoadFrom(file.FullName);
        if (store.Config.Normalize())
        {
            store._dirty = true;
        }

        foreach (var setting in ConfigSchema.AllSettings)
        {
            store._lastTokens[setting] = store.Token(setting);
        }

        Instance = store;
        if (!File.Exists(file.FullName) || store._dirty)
        {
            store.MarkChanged();
        }

        return store;
    }

    private static ConfigStore LoadFrom(string path)
    {
        if (ConfigFiles.RecoverFromDowngrade(path, static text => JObject.Parse(text).ContainsKey("Format")) is { } downgraded)
        {
            Report($"An older version of GatherBuddy Reborn replaced the settings file. The settings this version saved last were restored, and the older file was kept as {Path.GetFileName(downgraded)}.");
        }

        foreach (var candidate in new[] { path, ConfigFiles.BackupPath(path) })
        {
            if (!File.Exists(candidate))
            {
                continue;
            }

            JObject root;
            try
            {
                root = JObject.Parse(File.ReadAllText(candidate));
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Error($"Could not read the configuration from {candidate}:\n{e}");
                if (candidate == path)
                {
                    var kept = ConfigFiles.Quarantine(candidate);
                    Report($"The settings file could not be read and was kept as {Path.GetFileName(kept ?? candidate)}.");
                }

                continue;
            }

            if (candidate != path)
            {
                Report($"Settings were restored from {Path.GetFileName(candidate)}.");
            }

            if (root.ContainsKey("Format"))
            {
                var store = new ConfigStore(path, new Configuration());
                store.LoadStandard(root, candidate);
                return store;
            }

            if (candidate == path && ImportLegacy(path, candidate, static () => Dalamud.PluginInterface.GetPluginConfig() as Configuration) is { } legacy)
            {
                return legacy;
            }
        }

        if (File.Exists(path) || File.Exists(ConfigFiles.BackupPath(path)))
        {
            Report("No readable settings were found, so every setting is back to its default.");
        }

        var fresh = new ConfigStore(path, new Configuration());
        fresh._dirty = true;
        return fresh;
    }

    private static ConfigStore? ImportLegacy(string path, string candidate, Func<Configuration?> read)
    {
        Configuration? legacy;
        try
        {
            legacy = read();
        }
        catch (Exception e)
        {
            GatherBuddy.Log.Error($"Could not import the old settings file {candidate}:\n{e}");
            legacy = null;
        }

        if (legacy == null)
        {
            var kept = ConfigFiles.Quarantine(candidate);
            Report($"The old settings file could not be read and was kept as {Path.GetFileName(kept ?? candidate)}.");
            return null;
        }

        ConfigFiles.KeepPreStandardCopy(candidate);
        legacy.RunLegacyMigrations();
        var store = new ConfigStore(path, legacy);
        foreach (var setting in ConfigSchema.AllSettings)
        {
            var value = ConfigValidation.Validate(setting, setting.GetBoxed(legacy), out _);
            setting.SetBoxed(legacy, value);
        }

        store._dirty = true;
        GatherBuddy.Log.Information($"[Config] Imported the old settings file; a copy was kept as {Path.GetFileName(ConfigFiles.PreStandardPath(path))}.");
        return store;
    }

    private void LoadStandard(JObject root, string source)
    {
        var format = root["Format"]?.Type == JTokenType.Integer ? root.Value<int>("Format") : 0;
        if (format > FormatVersion)
        {
            _readOnly = true;
            Report("The settings file comes from a newer version of GatherBuddy Reborn, so settings won't be saved this session.");
        }

        _profiles = root["Profiles"]?.DeepClone() ?? new JObject();
        var keptCopy = false;
        if (root["Nodes"] is not JObject nodes)
        {
            return;
        }

        foreach (var property in nodes.Properties())
        {
            var node = ConfigSchema.FindNode(property.Name);
            if (node == null)
            {
                _unknownNodes[property.Name] = property.Value.DeepClone();
                continue;
            }

            try
            {
                LoadNode(node, property.Value);
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Error($"Could not load the settings node {node.Key}:\n{e}");
                ResetNode(node);
                if (!keptCopy)
                {
                    keptCopy = true;
                    var kept = ConfigFiles.Quarantine(source, true);
                    Report($"The '{node.Key}' settings could not be read and are back to their defaults. The file was kept as {Path.GetFileName(kept ?? source)}.");
                }
                else
                {
                    Report($"The '{node.Key}' settings could not be read and are back to their defaults.");
                }
            }
        }
    }

    private void LoadNode(ConfigNodeInfo node, JToken token)
    {
        if (token is not JObject obj)
        {
            throw new InvalidDataException("The node is not an object.");
        }

        var version = obj["Version"]?.Type == JTokenType.Integer ? obj.Value<int>("Version") : 1;
        var values = obj["Values"] as JObject ?? [];
        var extras = new JObject();
        foreach (var property in obj.Properties())
        {
            if (property.Name is not ("Version" or "Values"))
            {
                extras[property.Name] = property.Value.DeepClone();
            }
        }

        if (extras.Count > 0)
        {
            _nodeExtras[node] = extras;
        }

        if (version > node.Version)
        {
            _newerNodes[node] = (JObject)obj.DeepClone();
            Report($"The '{node.Key}' settings come from a newer version of GatherBuddy Reborn and won't be saved this session.");
        }
        else
        {
            values = (JObject)values.DeepClone();
            for (var step = Math.Max(version, 1); step < node.Version; ++step)
            {
                values = node.Migrations[step - 1](values) ?? throw new InvalidDataException($"Migration step {step} returned nothing.");
            }
        }

        var unknown = new JObject();
        foreach (var property in values.Properties())
        {
            if (node.Find(property.Name) == null && node.FindFormer(property.Name) == null && !node.Retired.Contains(property.Name))
            {
                unknown[property.Name] = property.Value.DeepClone();
            }
        }

        if (unknown.Count > 0)
        {
            _unknownValues[node] = unknown;
        }

        foreach (var setting in node.Settings)
        {
            var value = values[setting.Key];
            for (var i = 0; value == null && i < setting.FormerKeys.Count; ++i)
            {
                value = values[setting.FormerKeys[i]];
            }

            if (value == null)
            {
                continue;
            }

            object? parsed;
            try
            {
                parsed = ConfigJson.ToValue(value, setting.ValueType);
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Warning($"[Config] {setting.Path} has an unreadable value and uses its default: {e.Message}");
                continue;
            }

            var validated = ConfigValidation.Validate(setting, parsed, out var valid);
            if (!valid)
            {
                GatherBuddy.Log.Warning($"[Config] {setting.Path} has an invalid value and uses its default.");
                continue;
            }

            setting.SetBoxed(Config, validated);
            _stored.Add(setting);
        }
    }

    private void ResetNode(ConfigNodeInfo node)
    {
        foreach (var setting in node.Settings)
        {
            setting.SetBoxed(Config, setting.CreateDefault());
            _stored.Remove(setting);
        }

        _unknownValues.Remove(node);
        _nodeExtras.Remove(node);
        _newerNodes.Remove(node);
    }

    public bool IsStored(ConfigSetting setting)
    {
        if (_stored.Contains(setting))
        {
            return true;
        }

        return _overrides.TryGetValue(setting, out var state)
            ? !JToken.DeepEquals(state.UserToken, setting.DefaultToken)
            : !setting.IsDefaultIn(Config);
    }

    public string? OverrideOwner(ConfigSetting setting)
        => _overrides.TryGetValue(setting, out var state) && state.Entries.Count > 0 ? state.Entries[^1].Owner : null;

    public void MarkChanged()
    {
        var now = Environment.TickCount64;
        if (!_dirty)
        {
            _dirty = true;
            _firstChange = now;
        }

        _lastChange = now;
    }

    public bool Set(ConfigSetting setting, object? value)
    {
        var validated = ConfigValidation.Validate(setting, value, out var valid);
        if (!valid)
        {
            return false;
        }

        _overrides.Remove(setting);
        setting.SetBoxed(Config, validated);
        _stored.Add(setting);
        MarkChanged();
        Raise(setting);
        return true;
    }

    public bool Set<T>(ConfigSetting<T> setting, T value)
        => Set((ConfigSetting)setting, value);

    public void Reset(ConfigSetting setting)
    {
        _overrides.Remove(setting);
        setting.SetBoxed(Config, setting.CreateDefault());
        _stored.Remove(setting);
        MarkChanged();
        Raise(setting);
    }

    public bool SetTemporary(string owner, ConfigSetting setting, object? value)
    {
        var validated = ConfigValidation.Validate(setting, value, out var valid);
        if (!valid || string.IsNullOrWhiteSpace(owner))
        {
            return false;
        }

        if (!_overrides.TryGetValue(setting, out var state))
        {
            state = new OverrideState(FileToken(setting));
            _overrides[setting] = state;
        }

        state.Entries.RemoveAll(e => e.Owner.Equals(owner, StringComparison.OrdinalIgnoreCase));
        var token = ConfigJson.ToToken(validated);
        state.Entries.Add((owner, token));
        state.Applied = token;
        setting.SetBoxed(Config, validated);
        Raise(setting);
        return true;
    }

    public int ClearTemporary(string owner)
    {
        var cleared = 0;
        foreach (var (setting, state) in new List<KeyValuePair<ConfigSetting, OverrideState>>(_overrides))
        {
            if (state.Entries.RemoveAll(e => e.Owner.Equals(owner, StringComparison.OrdinalIgnoreCase)) == 0)
            {
                continue;
            }

            ++cleared;
            if (!JToken.DeepEquals(Token(setting), state.Applied))
            {
                _overrides.Remove(setting);
                continue;
            }

            if (state.Entries.Count > 0)
            {
                state.Applied = state.Entries[^1].Value;
                setting.SetBoxed(Config, ConfigJson.ToValue(state.Applied, setting.ValueType));
            }
            else
            {
                _overrides.Remove(setting);
                setting.SetBoxed(Config, ConfigJson.ToValue(state.UserToken, setting.ValueType));
            }

            Raise(setting);
        }

        return cleared;
    }

    public void Update()
    {
        var now = Environment.TickCount64;
        ConfigSiblingFile.TickAll(now, UiItemActive);
        ShowProblems();
        if (!_dirty || UiItemActive || now - _lastChange < SaveDelayMs && now - _firstChange < MaxSaveDelayMs)
        {
            return;
        }

        _dirty = false;
        if (Snapshot() is { } text)
        {
            _writer.Enqueue(text);
        }
    }

    public void Flush()
    {
        if (_dirty)
        {
            _dirty = false;
            if (Snapshot() is { } text)
            {
                _writer.Enqueue(text);
            }
        }

        _writer.WaitIdle(TimeSpan.FromSeconds(5));
        ConfigSiblingFile.FlushAll();
    }

    public void Dispose()
    {
        Flush();
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private string? Snapshot()
    {
        DetectChanges();
        if (_readOnly)
        {
            return null;
        }

        var nodes = new JObject();
        foreach (var node in ConfigSchema.Nodes)
        {
            if (_newerNodes.TryGetValue(node, out var newer))
            {
                nodes[node.Key] = newer.DeepClone();
                continue;
            }

            var values = new JObject();
            foreach (var setting in node.Settings)
            {
                var token = FileToken(setting);
                if (_stored.Contains(setting) || !JToken.DeepEquals(token, setting.DefaultToken))
                {
                    values[setting.Key] = token;
                }
            }

            if (_unknownValues.TryGetValue(node, out var unknown))
            {
                foreach (var property in unknown.Properties())
                {
                    values[property.Name] = property.Value.DeepClone();
                }
            }

            var nodeObject = new JObject
            {
                ["Version"] = node.Version,
                ["Values"] = ConfigJson.Sorted(values),
            };
            if (_nodeExtras.TryGetValue(node, out var extras))
            {
                foreach (var property in extras.Properties())
                {
                    nodeObject[property.Name] = property.Value.DeepClone();
                }
            }

            nodes[node.Key] = nodeObject;
        }

        foreach (var property in _unknownNodes.Properties())
        {
            nodes[property.Name] = property.Value.DeepClone();
        }

        var root = new JObject
        {
            ["Format"] = FormatVersion,
            ["Nodes"] = ConfigJson.Sorted(nodes),
            ["Profiles"] = _profiles.DeepClone(),
        };
        return ConfigJson.Write(root, true);
    }

    private void DetectChanges()
    {
        foreach (var setting in ConfigSchema.AllSettings)
        {
            var token = Token(setting);
            if (_overrides.TryGetValue(setting, out var state) && !JToken.DeepEquals(token, state.Applied))
            {
                _overrides.Remove(setting);
            }

            if (_lastTokens.TryGetValue(setting, out var last) && JToken.DeepEquals(last, token))
            {
                continue;
            }

            _lastTokens[setting] = token;
            InvokeChanged(setting);
        }
    }

    private JToken Token(ConfigSetting setting)
        => ConfigJson.ToToken(setting.GetBoxed(Config));

    private JToken FileToken(ConfigSetting setting)
        => _overrides.TryGetValue(setting, out var state) ? state.UserToken : Token(setting);

    private void Raise(ConfigSetting setting)
    {
        _lastTokens[setting] = Token(setting);
        InvokeChanged(setting);
    }

    private void InvokeChanged(ConfigSetting setting)
    {
        _pendingRaises.Enqueue(setting);
        if (_raising)
        {
            return;
        }

        _raising = true;
        try
        {
            while (_pendingRaises.TryDequeue(out var next))
            {
                try
                {
                    Changed?.Invoke(next);
                }
                catch (Exception e)
                {
                    GatherBuddy.Log.Error($"[Config] Reacting to a change of {next.Path} failed:\n{e}");
                }
            }
        }
        finally
        {
            _raising = false;
        }
    }

    private static void ShowProblems()
    {
        if (Volatile.Read(ref _problemCount) == 0)
        {
            return;
        }

        string[] problems;
        lock (Problems)
        {
            problems = [.. Problems];
            Problems.Clear();
            Volatile.Write(ref _problemCount, 0);
        }

        Dalamud.Notifications.AddNotification(new Notification
        {
            Title = "GatherBuddy Reborn settings",
            Content = string.Join("\n", problems),
            MinimizedText = "Some settings could not be loaded.",
            Type = NotificationType.Warning,
            InitialDuration = TimeSpan.FromSeconds(30),
        });
    }

    private sealed class OverrideState(JToken userToken)
    {
        public JToken UserToken { get; } = userToken;
        public List<(string Owner, JToken Value)> Entries { get; } = [];
        public JToken Applied { get; set; } = JValue.CreateNull();
    }
}
