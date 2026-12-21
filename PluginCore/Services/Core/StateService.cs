using System.Diagnostics.CodeAnalysis;
using System.Security;
using Newtonsoft.Json;
using SCStreamDeck.Common;
using SCStreamDeck.Logging;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Installation;

namespace SCStreamDeck.Services.Core;

/// <summary>
///     Handles persistent storage and validation of plugin state.
/// </summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "Application-lifetime service; the semaphore is only used asynchronously and creates no wait handle.")]
public sealed class StateService(PathProviderService pathProvider, IFileSystem fileSystem)
{
    private readonly IFileSystem _fileSystem = fileSystem ?? throw new ArgumentNullException(nameof(fileSystem));
    private readonly Lock _lock = new();
    private readonly SemaphoreSlim _stateMutationGate = new(1, 1);

    private readonly PathProviderService
        _pathProvider = pathProvider ?? throw new ArgumentNullException(nameof(pathProvider));

    private PluginState? _cachedState;
    private bool _cacheInitialized;

    public event Action? TelemetryPreferenceChanged;
    internal event Action? ThemeChanged;

    public async Task<bool> GetPreferTelemetryAsync(CancellationToken cancellationToken = default) =>
        (await LoadStateAsync(cancellationToken).ConfigureAwait(false))?.PreferTelemetry ?? true;

    public async Task UpdatePreferTelemetryAsync(bool enabled, CancellationToken cancellationToken = default)
        => await MutateStateAsync(
                state => state with { PreferTelemetry = enabled },
                true,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);

    public async Task<PluginState?> LoadStateAsync(CancellationToken cancellationToken = default)
    {
        await _stateMutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await LoadStateCoreAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _stateMutationGate.Release();
        }
    }

    public async Task SaveStateAsync(PluginState state, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        bool telemetryPreferenceChanged = false;
        await _stateMutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            telemetryPreferenceChanged = await SaveStateCoreAsync(state, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _stateMutationGate.Release();
        }

        if (telemetryPreferenceChanged)
        {
            TelemetryPreferenceChanged?.Invoke();
        }
    }

    public async Task<IReadOnlyList<SCInstallCandidate>?> GetCachedCandidatesAsync(
        CancellationToken cancellationToken = default)
    {
        PluginState? state = await LoadStateAsync(cancellationToken).ConfigureAwait(false);
        return state?.GetCachedCandidates();
    }

    public async Task UpdateInstallationAsync(SCChannel channel, InstallationState installation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(installation);

        await MutateStateAsync(
            currentState => currentState
                .WithInstallation(channel, installation)
                .WithLastInitialized(DateTime.UtcNow),
            true,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    public async Task RemoveInstallationAsync(SCChannel channel, CancellationToken cancellationToken = default) =>
        await MutateStateAsync(
                currentState => currentState.WithoutInstallation(channel),
                false,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);

    public async Task UpdateSelectedChannelAsync(SCChannel channel, CancellationToken cancellationToken = default) =>
        await MutateStateAsync(
                currentState => currentState.WithSelectedChannel(channel),
                true,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);

    public async Task<string?> GetSelectedThemeAsync(CancellationToken cancellationToken = default)
    {
        PluginState? state = await LoadStateAsync(cancellationToken).ConfigureAwait(false);
        return state?.SelectedTheme;
    }

    public async Task UpdateSelectedThemeAsync(string? themeFile, CancellationToken cancellationToken = default)
    {
        await MutateStateAsync(
                currentState => currentState.WithSelectedTheme(themeFile),
                true,
                cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        ThemeChanged?.Invoke();
    }

    public async Task DeleteStateFileAsync(CancellationToken cancellationToken = default)
    {
        bool notifyPreferenceChanged = false;
        await _stateMutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            string stateFile = _pathProvider.GetSecureCachePath(".plugin-state.json");
            if (_fileSystem.FileExists(stateFile))
            {
                _fileSystem.DeleteFile(stateFile);
            }

            lock (_lock)
            {
                notifyPreferenceChanged = true;
                _cachedState = null;
                _cacheInitialized = true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            Log.Err($"[{nameof(StateService)}] Failed to delete plugin state", ex);
        }
        finally
        {
            _stateMutationGate.Release();
        }

        if (notifyPreferenceChanged)
        {
            TelemetryPreferenceChanged?.Invoke();
            ThemeChanged?.Invoke();
        }
    }

    internal async Task<PluginState?> MutateStateAsync(
        Func<PluginState, PluginState> mutation,
        bool createIfMissing,
        bool saveUnchangedIfMissing = true,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mutation);

        PluginState? updatedState = null;
        bool telemetryPreferenceChanged = false;
        await _stateMutationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            PluginState? currentState = await LoadStateCoreAsync(cancellationToken).ConfigureAwait(false);
            if (currentState == null && !createIfMissing)
            {
                return null;
            }

            bool stateWasMissing = currentState == null;
            currentState ??= PluginState.CreateDefault();
            PluginState mutatedState = mutation(currentState);
            if ((!stateWasMissing || !saveUnchangedIfMissing) && mutatedState == currentState)
            {
                return currentState;
            }

            telemetryPreferenceChanged = await SaveStateCoreAsync(mutatedState, cancellationToken).ConfigureAwait(false);
            updatedState = GetCachedState();
        }
        finally
        {
            _stateMutationGate.Release();
        }

        if (telemetryPreferenceChanged)
        {
            TelemetryPreferenceChanged?.Invoke();
        }

        return updatedState;
    }

    private async Task<PluginState?> LoadStateCoreAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (_cacheInitialized)
            {
                return _cachedState;
            }
        }

        try
        {
            _ = _pathProvider.GetSecureCachePath(".plugin-state.json");
            PluginState? loadedState =
                await PluginState.LoadAsync(_fileSystem, _pathProvider.CacheDirectory, cancellationToken)
                    .ConfigureAwait(false);
            lock (_lock)
            {
                _cachedState = loadedState;
                _cacheInitialized = true;
                return _cachedState;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or SecurityException)
        {
            Log.Err($"[{nameof(StateService)}] Failed to load plugin state", ex);
            return null;
        }
    }

    private async Task<bool> SaveStateCoreAsync(PluginState state, CancellationToken cancellationToken)
    {
        try
        {
            _pathProvider.EnsureDirectoriesExist();
            _ = _pathProvider.GetSecureCachePath(".plugin-state.json");
            PluginState normalizedState = state.NormalizeForPersistence();
            await normalizedState.SaveAsync(_fileSystem, _pathProvider.CacheDirectory, cancellationToken)
                .ConfigureAwait(false);

            lock (_lock)
            {
                bool telemetryPreferenceChanged =
                    (_cachedState?.PreferTelemetry ?? true) != normalizedState.PreferTelemetry;
                _cachedState = normalizedState;
                _cacheInitialized = true;
                return telemetryPreferenceChanged;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or SecurityException)
        {
            Log.Err($"[{nameof(StateService)}] Failed to save plugin state", ex);
            throw;
        }
    }

    private PluginState? GetCachedState()
    {
        lock (_lock)
        {
            return _cachedState;
        }
    }
}
