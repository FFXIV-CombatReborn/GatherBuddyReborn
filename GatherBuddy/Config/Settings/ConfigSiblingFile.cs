using Newtonsoft.Json.Linq;
using System;
using System.IO;
using System.Threading;

namespace GatherBuddy.Config.Settings;

public sealed class ConfigSiblingFile
{
    private static readonly Lock RegisterLock = new();
    private static ConfigSiblingFile[] _registered = [];
    private static int _pending;

    private readonly Lock _lock = new();

    private readonly ConfigFileWriter _writer;
    private Func<JToken>? _snapshot;
    private long _firstChange;
    private long _lastChange;

    public ConfigSiblingFile(string fileName, int version)
        : this(Dalamud.PluginInterface.GetPluginConfigDirectory(), fileName, version)
    {
    }

    public ConfigSiblingFile(string directory, string fileName, int version)
    {
        FileName = fileName;
        Version = version;
        _writer = new ConfigFileWriter(Path.Combine(directory, fileName));
        lock (RegisterLock)
        {
            _registered = [.. _registered, this];
        }
    }

    public string FileName { get; }
    public int Version { get; }
    public bool ReadOnly { get; private set; }

    public string FullPath
        => _writer.Path;

    public bool Exists
        => File.Exists(FullPath) || File.Exists(ConfigFiles.BackupPath(FullPath));

    public T? Load<T>(Func<JToken, int, T> parse, string what, bool quarantine = true) where T : class
    {
        if (ConfigFiles.RecoverFromDowngrade(FullPath, static text => Unwrap(JToken.Parse(text)).Version > 0) is { } downgraded)
        {
            ConfigStore.Report($"An older version of GatherBuddy Reborn replaced {FileName}. The {what} this version saved last were restored, and the older file was kept as {Path.GetFileName(downgraded)}.");
        }

        foreach (var candidate in new[] { FullPath, ConfigFiles.BackupPath(FullPath) })
        {
            if (!File.Exists(candidate))
            {
                continue;
            }

            try
            {
                var token = JToken.Parse(File.ReadAllText(candidate));
                var (version, data) = Unwrap(token);
                ReadOnly = version > Version;
                var result = parse(data, version);
                if (version == 0)
                {
                    ConfigFiles.KeepPreStandardCopy(candidate);
                }

                if (candidate != FullPath)
                {
                    ConfigStore.Report($"{what} were restored from {Path.GetFileName(candidate)}.");
                }

                if (ReadOnly)
                {
                    ConfigStore.Report($"{what} come from a newer version of GatherBuddy Reborn and won't be saved this session.");
                }

                return result;
            }
            catch (Exception e)
            {
                GatherBuddy.Log.Error($"Could not load {what} from {candidate}:\n{e}");
                if (quarantine && candidate == FullPath)
                {
                    var kept = ConfigFiles.Quarantine(candidate);
                    ConfigStore.Report($"{what} could not be read. The file was kept as {Path.GetFileName(kept ?? candidate)}.");
                }
            }
        }

        return null;
    }

    public void Save(Func<JToken> snapshot)
    {
        if (ReadOnly)
        {
            return;
        }

        var now = Environment.TickCount64;
        lock (_lock)
        {
            if (_snapshot == null)
            {
                _firstChange = now;
                Interlocked.Increment(ref _pending);
            }

            _snapshot = snapshot;
            _lastChange = now;
        }
    }

    internal static void TickAll(long now, bool itemActive)
    {
        if (Volatile.Read(ref _pending) == 0)
        {
            return;
        }

        foreach (var file in Volatile.Read(ref _registered))
        {
            file.Tick(now, itemActive, false);
        }
    }

    internal static void FlushAll()
    {
        foreach (var file in Volatile.Read(ref _registered))
        {
            file.Tick(Environment.TickCount64, false, true);
            file._writer.WaitIdle(TimeSpan.FromSeconds(5));
        }
    }

    private void Tick(long now, bool itemActive, bool force)
    {
        Func<JToken>? snapshot;
        lock (_lock)
        {
            snapshot = _snapshot;
            if (snapshot == null || !force && (itemActive || now - _lastChange < ConfigStore.SaveDelayMs && now - _firstChange < ConfigStore.MaxSaveDelayMs))
            {
                return;
            }

            _snapshot = null;
            Interlocked.Decrement(ref _pending);
        }

        try
        {
            var envelope = new JObject
            {
                ["Version"] = Version,
                ["Data"] = snapshot(),
            };
            _writer.Enqueue(ConfigJson.Write(envelope, true));
        }
        catch (Exception e)
        {
            GatherBuddy.Log.Error($"Could not save {FileName}:\n{e}");
        }
    }

    private static (int Version, JToken Data) Unwrap(JToken token)
    {
        if (token is JObject obj && obj.Count == 2 && obj["Version"] is { Type: JTokenType.Integer } version && obj["Data"] is { } data)
        {
            return (version.Value<int>(), data);
        }

        return (0, token);
    }
}
