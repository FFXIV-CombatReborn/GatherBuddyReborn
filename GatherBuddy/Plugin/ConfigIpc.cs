using GatherBuddy.Config.Settings;
using System;

namespace GatherBuddy.Plugin;

public sealed class ConfigIpc : IDisposable
{
    private readonly ConfigStore _store;
    private readonly EzIPCDisposalToken[] _tokens;

    [EzIPCEvent("Config.Changed")]
    public Action<string> ConfigChanged = null!;

    public ConfigIpc(ConfigStore store)
    {
        _store = store;
        _tokens = EzIPC.Init(this, GatherBuddy.InternalName);
        _store.Changed += OnChanged;
    }

    [EzIPC("Config.Get")]
    public string? Get(string path)
        => ConfigSchema.FindPath(path) is { } setting ? ConfigJson.Format(setting.GetBoxed(_store.Config)) : null;

    [EzIPC("Config.Set")]
    public bool Set(string path, string? value)
        => value != null
         && ConfigSchema.FindPath(path) is { } setting
         && ConfigJson.TryParse(setting, value, out var parsed, out _)
         && OnFrameworkThread(() => _store.Set(setting, parsed));

    [EzIPC("Config.SetTemporary")]
    public bool SetTemporary(string owner, string path, string? value)
        => value != null
         && ConfigSchema.FindPath(path) is { } setting
         && ConfigJson.TryParse(setting, value, out var parsed, out _)
         && OnFrameworkThread(() => _store.SetTemporary(owner, setting, parsed));

    [EzIPC("Config.ClearTemporary")]
    public int ClearTemporary(string owner)
        => OnFrameworkThread(() => _store.ClearTemporary(owner));

    [EzIPC("Config.Reset")]
    public bool Reset(string path)
    {
        if (ConfigSchema.FindPath(path) is not { } setting)
        {
            return false;
        }

        return OnFrameworkThread(() =>
        {
            _store.Reset(setting);
            return true;
        });
    }

    public void Dispose()
    {
        _store.Changed -= OnChanged;
        foreach (var token in _tokens)
        {
            token.Dispose();
        }
    }

    private static T OnFrameworkThread<T>(Func<T> action)
        => Dalamud.Framework.RunOnFrameworkThread(action).GetAwaiter().GetResult();

    private void OnChanged(ConfigSetting setting)
    {
        try
        {
            ConfigChanged?.Invoke(setting.Path);
        }
        catch (Exception e)
        {
            GatherBuddy.Log.Debug($"[Config] Config.Changed IPC subscribers failed: {e.Message}");
        }
    }
}
