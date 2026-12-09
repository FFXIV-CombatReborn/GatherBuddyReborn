using System;
using System.Diagnostics;
using System.Threading;

namespace GatherBuddy.Plugin;

public sealed class GatherBuddyIpc : IDisposable
{
    public const int IpcVersion = 2;

    private readonly GatherBuddy _plugin;
    private readonly EzIPCDisposalToken[] _ipcTokens;
    private int _disposed;

    private bool IsDisposed
        => Volatile.Read(ref _disposed) != 0;

    public GatherBuddyIpc(GatherBuddy plugin)
    {
        _plugin = plugin;
        _ipcTokens = EzIPC.Init(this, GatherBuddy.InternalName);
        Debug.Assert(AutoGatherWaiting != null);
        Debug.Assert(AutoGatherEnabledChanged != null);
    }

#pragma warning disable CA1822 // Mark members as static
    [EzIPC]
    public int Version()
        => IpcVersion;

    [EzIPC]
    public uint Identify(string text)
    {
        if (IsDisposed)
        {
            return 0;
        }

        var identificator = _plugin.Executor?.Identificator;
        return identificator?.IdentifyGatherable(text)?.ItemId
         ?? identificator?.IdentifyFish(text)?.ItemId ?? 0;
    }

    [EzIPC]
    public bool IsAutoGatherEnabled()
        => !IsDisposed && GatherBuddy.AutoGather?.Enabled == true;

    [EzIPC]
    public string GetAutoGatherStatusText()
        => IsDisposed ? string.Empty : GatherBuddy.AutoGather?.AutoStatus ?? string.Empty;

    [EzIPC]
    public void SetAutoGatherEnabled(bool enabled)
    {
        if (IsDisposed || GatherBuddy.AutoGather == null)
        {
            return;
        }

        GatherBuddy.AutoGather.Enabled = enabled;
    }

    [EzIPC]
    public bool IsAutoGatherWaiting()
        => !IsDisposed && GatherBuddy.AutoGather?.Waiting == true;

    [EzIPCEvent]
    public Action AutoGatherWaiting;

    [EzIPCEvent]
    public Action<bool> AutoGatherEnabledChanged;

#pragma warning restore CA1822 // Mark members as static

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        foreach (var token in _ipcTokens)
        {
            try
            {
                token.Dispose();
            }
            catch (Exception ex)
            {
                GatherBuddy.Log?.Error($"[GatherBuddyIpc] Error while unregistering IPC provider: {ex}");
            }
        }

        AutoGatherWaiting = null!;
        AutoGatherEnabledChanged = null!;
    }
}
