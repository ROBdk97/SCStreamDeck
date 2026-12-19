using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using SCStreamDeck.Logging;
using SCStreamDeck.Models;

namespace SCStreamDeck.Services.Core;

internal sealed class RunningGameChannelService : IAsyncDisposable
{
    private readonly Func<IReadOnlyList<string?>> _getExecutablePaths;
    private readonly Func<CancellationToken, Task<PluginState?>> _loadState;
    private readonly Func<bool> _isInitialized;
    private readonly Func<SCChannel> _currentChannel;
    private readonly Func<SCChannel, CancellationToken, Task<bool>> _switchChannel;
    private readonly CancellationTokenSource _stop = new();
    private Task? _run;

    public RunningGameChannelService(InitializationService initialization, StateService state)
        : this(GetExecutablePaths, state.LoadStateAsync, () => initialization.IsInitialized,
            () => initialization.CurrentChannel, initialization.SwitchChannelAsync)
    {
    }

    internal RunningGameChannelService(
        Func<IReadOnlyList<string?>> getExecutablePaths,
        Func<CancellationToken, Task<PluginState?>> loadState,
        Func<bool> isInitialized,
        Func<SCChannel> currentChannel,
        Func<SCChannel, CancellationToken, Task<bool>> switchChannel)
    {
        _getExecutablePaths = getExecutablePaths;
        _loadState = loadState;
        _isInitialized = isInitialized;
        _currentChannel = currentChannel;
        _switchChannel = switchChannel;
    }

    public void Start() => _run ??= RunAsync(_stop.Token);

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_run != null)
        {
            await _run.ConfigureAwait(false);
        }
        _stop.Dispose();
    }

    internal async Task SynchronizeAsync(CancellationToken token)
    {
        if (!_isInitialized()) return;
        PluginState? state = await _loadState(token).ConfigureAwait(false);
        if (state == null) return;

        IReadOnlyList<string?> paths = _getExecutablePaths();
        SCChannel? target = paths.Count == 0 ? state.SelectedChannel : FindRunningChannel(paths, state);
        if (target is not { } channel || channel == _currentChannel()) return;

        if (await _switchChannel(channel, token).ConfigureAwait(false))
        {
            Log.Info($"[{nameof(RunningGameChannelService)}] Selected {channel} " +
                (paths.Count == 0 ? "(saved preference)" : "(running game)"));
        }
    }

    internal static SCChannel? FindRunningChannel(IReadOnlyList<string?> paths, PluginState state)
    {
        SCChannel? found = null;
        foreach (string? executable in paths)
        {
            if (string.IsNullOrWhiteSpace(executable)) return null;
            SCChannel[] matches = Enum.GetValues<SCChannel>()
                .Where(channel => state.GetInstallation(channel) is { } installation &&
                    string.Equals(executable,
                        Path.Combine(installation.ChannelPath, "Bin64", "StarCitizen.exe"),
                        StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (matches.Length != 1 || found.HasValue && found.Value != matches[0]) return null;
            found = matches[0];
        }
        return found;
    }

    private async Task RunAsync(CancellationToken token)
    {
        using PeriodicTimer timer = new(TimeSpan.FromSeconds(2));
        try
        {
            do
            {
                try
                {
                    await SynchronizeAsync(token).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Log.Warn($"[{nameof(RunningGameChannelService)}] Channel detection failed: {ex.Message}");
                }
            }
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
        }
    }

    private static IReadOnlyList<string?> GetExecutablePaths()
    {
        Process[] processes = Process.GetProcessesByName("StarCitizen");
        try
        {
            List<string?> paths = [];
            foreach (Process process in processes)
            {
                try
                {
                    using SafeProcessHandle handle = OpenProcess(0x1000, false, process.Id);
                    char[] path = new char[32768];
                    int size = path.Length;
                    paths.Add(!handle.IsInvalid && QueryFullProcessImageName(handle, 0, path, ref size)
                        ? new string(path, 0, size) : null);
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    paths.Add(null);
                }
            }
            return paths;
        }
        finally
        {
            foreach (Process process in processes) process.Dispose();
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern SafeProcessHandle OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int id);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(
        SafeProcessHandle process, uint flags, [Out] char[] path, ref int size);
}
