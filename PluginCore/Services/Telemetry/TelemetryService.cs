using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Grpc.Core;
using ROBdk97.ScLocalTelemetry;
using ROBdk97.ScLocalTelemetry.Actions;
using ROBdk97.ScLocalTelemetry.Client;
using ROBdk97.ScLocalTelemetry.Dynamic;
using ROBdk97.ScLocalTelemetry.Fields;
using ROBdk97.ScLocalTelemetry.Models;
using ROBdk97.ScLocalTelemetry.Streaming;
using SCStreamDeck.Logging;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Core;
using SessionSnapshot = ROBdk97.ScLocalTelemetry.Streaming.TelemetrySnapshot;

namespace SCStreamDeck.Services.Telemetry;

internal sealed record TelemetrySnapshot(
    VehicleTelemetry? Vehicle,
    ActorTelemetry? Actor,
    TurretTelemetry? Turret,
    WeaponsTelemetry? Weapons = null,
    ForceFeedbackTelemetry? ForceFeedback = null)
{
    public static readonly TelemetrySnapshot Empty = new(null, null, null);
    public TelemetryHeader? Header { get; init; }
    public GameTelemetry? Game { get; init; }
    public TelemetryLifeEvents? Life { get; init; }
    public IReadOnlyDictionary<string, object?>? Fields { get; init; }
    public TelemetryFieldCatalog Catalog { get; init; } = TelemetryFieldCatalog.Bundled;

    public TelemetrySnapshot Apply(TelemetryStreamEvent item) => item.Kind switch
    {
        TelemetryStreamEventKind.Disconnected or TelemetryStreamEventKind.Connecting
            or TelemetryStreamEventKind.Unauthenticated or TelemetryStreamEventKind.Faulted => Empty,
        TelemetryStreamEventKind.Frame when item.Frame != null => Apply(item.Frame),
        _ => this
    };

    public TelemetrySnapshot Apply(TelemetryFrame frame)
    {
        bool resetActor = frame.Events.Contains(GameEventType.ActorDead) ||
                          frame.Events.Contains(GameEventType.ActorRespawn);
        bool leftSeat = frame.Events.Contains(GameEventType.ActorLeaveSeat) || resetActor;
        return new TelemetrySnapshot(
            leftSeat ? null : frame.Vehicle ?? Vehicle,
            frame.Actor ?? (resetActor ? null : Actor),
            leftSeat ? null : frame.Turret ?? Turret,
            leftSeat ? null : frame.Weapons ?? Weapons,
            frame.ForceFeedback ?? ForceFeedback)
        {
            Header = frame.Header ?? Header,
            Game = frame.Game ?? Game
        };
    }
}

internal sealed class TelemetryService : IDisposable
{
    private readonly object _sessionGate = new();
    private readonly SemaphoreSlim _passphraseUpdateGate = new(1, 1);
    private readonly ITelemetryPassphraseStore _passphraseStore;
    private readonly Func<SCChannel, Task<string?>> _readProfilePassphrase;
    private readonly Func<string?, ITelemetrySessionSource> _createSession;
    private readonly Func<SCChannel, CancellationToken, Task<DynamicTelemetrySchema>> _loadSchema;
    private readonly InitializationService? _initializationService;
    private readonly TimeProvider _time;
    private readonly TelemetryStateProjection _projection = new();
    private readonly TelemetryActionDispatcher _dispatcher;
    private readonly HashSet<Channel<TelemetrySnapshot>> _watchers = [];
    private ITelemetrySessionSource _session;
    private CancellationTokenSource _sessionStop;
    private TaskCompletionSource _sessionChanged = NewSignal();
    private SessionSnapshot? _sourceSnapshot;
    private TelemetrySnapshot _snapshot = TelemetrySnapshot.Empty;
    private TelemetryFieldCatalog _catalog = TelemetryFieldCatalog.Bundled;
    private TelemetryConnectionState _connectionState = TelemetryConnectionState.Connecting;
    private TelemetryStreamEventKind? _transportState;
    private Dictionary<string, GameAction>? _actions;
    private ActionStatus? _lastActionStatus;
    private DateTimeOffset _nextConnectionAttempt;
    private ValueList<GameAction>? _sourceActions;
    private long _connectionGeneration;
    private SCChannel _channel;
    private string? _passphrase;
    private TelemetryPassphraseSource _passphraseSource;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _run;
    private readonly Task _health;

    public TelemetryService(InitializationService initializationService, StateService stateService) : this(
        new TelemetryPassphraseStore(initializationService.CurrentChannel), initializationService.CurrentChannel,
        passphrase => new TelemetrySessionSource(CreateSession(passphrase)),
        loadSchema: new TelemetrySchemaSource(stateService).LoadAsync)
    {
        _readProfilePassphrase = new TelemetryProfileCredentialSource(stateService).ReadAsync;
        _initializationService = initializationService;
        initializationService.KeybindingsStateChanged += OnChannelChanged;
        OnChannelChanged();
    }

    internal TelemetryService(
        ITelemetryPassphraseStore passphraseStore,
        SCChannel initialChannel,
        Func<string?, TelemetrySession>? createSession = null)
        : this(passphraseStore, initialChannel,
            passphrase => new TelemetrySessionSource((createSession ?? CreateSession)(passphrase)), TimeProvider.System)
    {
    }

    internal TelemetryService(
        ITelemetryPassphraseStore passphraseStore,
        SCChannel initialChannel,
        Func<string?, ITelemetrySessionSource> createSession,
        TimeProvider? timeProvider = null,
        Func<SCChannel, Task<string?>>? readProfilePassphrase = null,
        Func<SCChannel, CancellationToken, Task<DynamicTelemetrySchema>>? loadSchema = null)
    {
        _passphraseStore = passphraseStore;
        _readProfilePassphrase = readProfilePassphrase ?? (_ => Task.FromResult<string?>(null));
        _createSession = createSession;
        _loadSchema = loadSchema ?? ((_, _) => Task.FromResult(DynamicTelemetrySchema.Bundled));
        _time = timeProvider ?? TimeProvider.System;
        _dispatcher = new TelemetryActionDispatcher(_time);
        _channel = initialChannel;
        _passphrase = LoadPassphrase(initialChannel);
        _passphraseSource = _passphrase == null ? TelemetryPassphraseSource.None : TelemetryPassphraseSource.Manual;
        _session = _createSession(_passphrase);
        _sessionStop = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        _run = RunAsync(_stop.Token);
        _health = MonitorHealthAsync(_stop.Token);
    }

    public event Action? StatusChanged;

    public TelemetryOption[] StatOptions
    {
        get { lock (_sessionGate) return TelemetryCatalog.GetStats(_catalog); }
    }

    public SCChannel Channel
    {
        get { lock (_sessionGate) return _channel; }
    }

    public TelemetrySnapshot Snapshot
    {
        get { lock (_sessionGate) return _snapshot; }
    }

    public ITelemetryClient Client
    {
        get { lock (_sessionGate) return _session.Client; }
    }
    public bool PassphraseConfigured
    {
        get { lock (_sessionGate) return _passphrase != null; }
    }
    public TelemetryPassphraseSource PassphraseSource
    {
        get { lock (_sessionGate) return _passphraseSource; }
    }
    public TelemetryConnectionState ConnectionState
    {
        get { lock (_sessionGate) return _connectionState; }
    }

    public bool? ActionsAvailable
    {
        get { lock (_sessionGate) return _connectionState == TelemetryConnectionState.Connected && _actions != null ? _actions.Count > 0 : null; }
    }

    public ActionStatus? LastActionStatus
    {
        get { lock (_sessionGate) return _lastActionStatus; }
    }

    public TelemetryOption[] GetActionOptions(string? selected, IEnumerable<KeybindingAction>? cached = null)
    {
        lock (_sessionGate)
        {
            return TelemetryActionCatalog.GetOptions(_actions?.Values ?? Enumerable.Empty<GameAction>(), cached ?? [], selected);
        }
    }

    public bool? IsActionAvailable(string? action)
    {
        lock (_sessionGate)
        {
            return string.IsNullOrWhiteSpace(action) ? false
                : _connectionState != TelemetryConnectionState.Connected || _actions == null ? null
                : _actions.ContainsKey(action);
        }
    }

    public string[] GetAvailableActionNames()
    {
        lock (_sessionGate)
        {
            return _connectionState == TelemetryConnectionState.Connected && _actions != null
                ? [.. _actions.Keys] : [];
        }
    }

    public Task<ActionResult> TriggerActionAsync(string? action, CancellationToken token) =>
        ExecuteActionAsync(action, () => IsActionAvailable(action), token);

    public bool? IsToggleAvailable(string? key)
    {
        lock (_sessionGate)
        {
            GameToggle? toggle = TelemetryCatalog.FindToggle(key);
            return toggle == null ? false
                : _connectionState != TelemetryConnectionState.Connected || _actions == null ? null
                : _actions.ContainsKey(toggle.OnAction) && _actions.ContainsKey(toggle.OffAction);
        }
    }

    public Task<ActionResult> SetToggleAsync(string key, bool target, CancellationToken token)
    {
        GameToggle? toggle = TelemetryCatalog.FindToggle(key);
        return ExecuteActionAsync(toggle == null ? null : target ? toggle.OnAction : toggle.OffAction,
            () => IsToggleAvailable(key), token);
    }

    public Task<ActionResult> CycleFieldAsync(string selection, bool forward, CancellationToken token)
    {
        var field = TelemetryCatalog.FindField(selection);
        string? action = forward ? field?.CycleForward : field?.CycleBackward;
        return ExecuteActionAsync(action, () =>
        {
            if (action == null || field == null) return false;
            if (_connectionState != TelemetryConnectionState.Connected || _actions == null) return null;
            if (!_actions.ContainsKey(action)) return false;
            object? value = _snapshot.Fields?.GetValueOrDefault(field.Id);
            return value is int ordinal && ordinal != 0 && field.States?.ContainsKey(ordinal) == true ? true : null;
        }, token);
    }

    public bool ReconnectNow(SCChannel channel)
    {
        TaskCompletionSource changed;
        lock (_sessionGate)
        {
            if (_stop.IsCancellationRequested || channel != _channel ||
                _connectionState is not (TelemetryConnectionState.Connecting or TelemetryConnectionState.Disconnected or TelemetryConnectionState.Error))
                return false;
            try { _session.ReconnectNow(); }
            catch (ObjectDisposedException) { return false; }
            _nextConnectionAttempt = _time.GetUtcNow();
            changed = _sessionChanged;
            _sessionChanged = NewSignal();
        }
        changed.TrySetResult();
        return true;
    }

    private async Task<ActionResult> ExecuteActionAsync(string? action, Func<bool?> availability, CancellationToken token)
    {
        ITelemetrySessionSource session;
        CancellationToken sessionToken;
        long generation;
        ActionResult result;
        lock (_sessionGate)
        {
            session = _session;
            sessionToken = _sessionStop.Token;
            generation = _connectionGeneration;
            result = availability() switch
            {
                false => new ActionResult(ActionStatus.UnknownAction, "The game does not advertise this action."),
                null => new ActionResult(ActionStatus.Unknown, "Action availability is unknown."),
                _ => new ActionResult(ActionStatus.Ok, "")
            };
        }
        if (result.IsSuccess && action != null)
        {
            try
            {
                result = await _dispatcher.ExecuteAsync(action,
                    ct => session.Client.TriggerActionAsync(action, cancellationToken: ct), token, sessionToken)
                    .ConfigureAwait(false);
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.Unauthenticated)
            {
                MarkAuthenticationFailed(session, generation);
                return new ActionResult(ActionStatus.Unknown, "Telemetry authentication failed.");
            }
            catch (Exception ex) when (ex is RpcException ||
                ex is OperationCanceledException && !token.IsCancellationRequested)
            {
                result = new ActionResult(ActionStatus.Unknown, "The action result could not be confirmed.");
            }
        }
        lock (_sessionGate)
        {
            if (ReferenceEquals(session, _session) && generation == _connectionGeneration)
            {
                _lastActionStatus = result.Status;
            }
        }
        StatusChanged?.Invoke();
        return result;
    }

    public async Task SetPassphraseAsync(SCChannel channel, string? passphrase)
    {
        passphrase = TelemetryPassphrase.Parse(passphrase)?.Value;
        await _passphraseUpdateGate.WaitAsync(_stop.Token).ConfigureAwait(false);
        try
        {
            _stop.Token.ThrowIfCancellationRequested();
            _passphraseStore.Save(channel, passphrase);
            if (channel == Channel)
            {
                (string? resolved, TelemetryPassphraseSource source) = passphrase == null
                    ? await ResolvePassphraseAsync(channel).ConfigureAwait(false)
                    : (passphrase, TelemetryPassphraseSource.Manual);
                await ReplaceSessionAsync(channel, resolved, source).ConfigureAwait(false);
            }
        }
        finally
        {
            _passphraseUpdateGate.Release();
        }
    }

    public async Task SetChannelAsync(SCChannel channel)
    {
        await _passphraseUpdateGate.WaitAsync(_stop.Token).ConfigureAwait(false);
        try
        {
            _stop.Token.ThrowIfCancellationRequested();
            await ApplyChannelPassphraseAsync(channel).ConfigureAwait(false);
        }
        finally
        {
            _passphraseUpdateGate.Release();
        }
    }

    public async Task RefreshPassphraseAsync(SCChannel channel)
    {
        await _passphraseUpdateGate.WaitAsync(_stop.Token).ConfigureAwait(false);
        try
        {
            _stop.Token.ThrowIfCancellationRequested();
            if (channel == Channel)
            {
                ITelemetrySessionSource previous;
                lock (_sessionGate) previous = _session;
                await ApplyChannelPassphraseAsync(channel).ConfigureAwait(false);
                bool unchanged;
                lock (_sessionGate) unchanged = ReferenceEquals(previous, _session);
                if (unchanged) ReconnectNow(channel);
            }
        }
        finally
        {
            _passphraseUpdateGate.Release();
        }
    }

    private async Task ApplyChannelPassphraseAsync(SCChannel channel)
    {
        (string? passphrase, TelemetryPassphraseSource source) = await ResolvePassphraseAsync(channel).ConfigureAwait(false);
        bool changed;
        lock (_sessionGate)
        {
            changed = channel != _channel || !string.Equals(passphrase, _passphrase, StringComparison.Ordinal);
            if (!changed) _passphraseSource = source;
        }
        if (changed)
            await ReplaceSessionAsync(channel, passphrase, source).ConfigureAwait(false);
        else
            StatusChanged?.Invoke();
    }

    private async Task<(string?, TelemetryPassphraseSource)> ResolvePassphraseAsync(SCChannel channel)
    {
        string? manual = LoadPassphrase(channel);
        if (manual != null) return (manual, TelemetryPassphraseSource.Manual);
        string? profile = await _readProfilePassphrase(channel).ConfigureAwait(false);
        return TelemetryPassphrase.TryParse(profile, out TelemetryPassphrase? parsed) && parsed != null
            ? (parsed.Value, TelemetryPassphraseSource.GameProfile)
            : (null, TelemetryPassphraseSource.None);
    }

    private async Task ReplaceSessionAsync(SCChannel channel, string? passphrase, TelemetryPassphraseSource source)
    {
        ITelemetrySessionSource previous;
        ITelemetrySessionSource next = _createSession(passphrase);
        CancellationTokenSource previousStop;
        TaskCompletionSource changed;
        lock (_sessionGate)
        {
            previous = _session;
            previousStop = _sessionStop;
            _sessionStop = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
            changed = _sessionChanged;
            _sessionChanged = NewSignal();
            _session = next;
            _channel = channel;
            _passphrase = passphrase;
            _passphraseSource = source;
            _projection.Reset();
            _catalog = TelemetryFieldCatalog.Bundled;
            _projection.Catalog = _catalog;
            _sourceSnapshot = null;
            _transportState = null;
            _connectionState = TelemetryConnectionState.Connecting;
            ClearActionsLocked();
            PublishLocked(TelemetrySnapshot.Empty);
        }
        changed.TrySetResult();
        previousStop.Cancel();
        try
        {
            await previous.DisposeAsync().ConfigureAwait(false);
        }
        finally
        {
            previousStop.Dispose();
        }
        StatusChanged?.Invoke();
    }

    private void OnChannelChanged() => _ = SyncChannelAsync();

    private async Task SyncChannelAsync()
    {
        try
        {
            if (_initializationService != null)
            {
                await SetChannelAsync(_initializationService.CurrentChannel).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Log.Warn($"[Telemetry] Channel update failed: {ex.Message}");
        }
    }

    public IAsyncEnumerable<bool?> WatchToggleAsync(string selection, CancellationToken token) =>
        WatchStateAsync(snapshot => TelemetryCatalog.GetToggle(selection, snapshot), token);

    public async IAsyncEnumerable<T> WatchStateAsync<T>(
        Func<TelemetrySnapshot, T> selector, [EnumeratorCancellation] CancellationToken token)
    {
        Channel<TelemetrySnapshot> watcher = System.Threading.Channels.Channel.CreateBounded<TelemetrySnapshot>(
            new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
        lock (_sessionGate)
        {
            watcher.Writer.TryWrite(_snapshot);
            if (_stop.IsCancellationRequested) watcher.Writer.TryComplete();
            else _watchers.Add(watcher);
        }
        try
        {
            bool first = true;
            T? previous = default;
            await foreach (TelemetrySnapshot snapshot in watcher.Reader.ReadAllAsync(token).ConfigureAwait(false))
            {
                T value = selector(snapshot);
                if (first || !EqualityComparer<T>.Default.Equals(value, previous))
                {
                    first = false;
                    previous = value;
                    yield return value;
                }
            }
        }
        finally
        {
            lock (_sessionGate) _watchers.Remove(watcher);
        }
    }

    private void PublishLocked(TelemetrySnapshot snapshot)
    {
        _snapshot = snapshot;
        foreach (Channel<TelemetrySnapshot> watcher in _watchers) watcher.Writer.TryWrite(snapshot);
    }

    private async Task RunAsync(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            ITelemetrySessionSource session;
            CancellationToken sessionToken;
            Task changed;
            SCChannel channel;
            lock (_sessionGate)
            {
                session = _session;
                sessionToken = _sessionStop.Token;
                changed = _sessionChanged.Task;
                channel = _channel;
            }
            try
            {
                DynamicTelemetrySchema schema = await _loadSchema(channel, sessionToken).ConfigureAwait(false);
                sessionToken.ThrowIfCancellationRequested();
                TelemetryFieldCatalog catalog = schema.IsFallback || ReferenceEquals(schema, DynamicTelemetrySchema.Bundled)
                    ? TelemetryFieldCatalog.Bundled : new(schema);
                lock (_sessionGate)
                {
                    if (!ReferenceEquals(session, _session)) continue;
                    session.SetSchema(schema);
                    _catalog = catalog;
                    _projection.Catalog = catalog;
                    PublishLocked(TelemetrySnapshot.Empty with { Catalog = catalog });
                }
                StatusChanged?.Invoke();
                TimeSpan delay;
                lock (_sessionGate) delay = _nextConnectionAttempt - _time.GetUtcNow();
                if (delay > TimeSpan.Zero) await Task.Delay(delay, _time, sessionToken).ConfigureAwait(false);
                lock (_sessionGate) _nextConnectionAttempt = _time.GetUtcNow() + TimeSpan.FromSeconds(1);
                await session.StartAsync(sessionToken).ConfigureAwait(false);
                await foreach (TelemetrySourceUpdate update in session.WatchAsync(sessionToken).ConfigureAwait(false))
                {
                    SessionSnapshot source = update.Snapshot;
                    if (source.Status == TelemetryStreamEventKind.Unauthenticated)
                    {
                        MarkAuthenticationFailed(session);
                        break;
                    }
                    bool statusChanged;
                    lock (_sessionGate)
                    {
                        if (!ReferenceEquals(session, _session)) break;
                        if (_connectionState == TelemetryConnectionState.AuthenticationFailed) break;
                        _sourceSnapshot = source;
                        if (_transportState != source.Status)
                        {
                            _transportState = source.Status;
                            if (source.Status != TelemetryStreamEventKind.Connected) ClearActionsLocked();
                        }
                        bool actionsChanged = !Equals(_sourceActions, source.Actions);
                        if (actionsChanged)
                        {
                            _sourceActions = source.Actions;
                            _actions = source.Actions is { } actions
                                ? actions.DistinctBy(action => action.Name).ToDictionary(action => action.Name, StringComparer.Ordinal)
                                : null;
                        }
                        statusChanged = ProjectLocked(update.DynamicFrame) || actionsChanged;
                    }
                    if (statusChanged) StatusChanged?.Invoke();
                }
                if (ConnectionState == TelemetryConnectionState.AuthenticationFailed)
                {
                    await changed.WaitAsync(token).ConfigureAwait(false);
                }
                else
                {
                    lock (_sessionGate)
                    {
                        if (ReferenceEquals(session, _session))
                        {
                            throw new InvalidOperationException("Telemetry stream ended.");
                        }
                    }
                }
            }
            catch (OperationCanceledException) when (sessionToken.IsCancellationRequested)
            {
                if (token.IsCancellationRequested) break;
                if (ConnectionState == TelemetryConnectionState.AuthenticationFailed)
                {
                    try { await changed.WaitAsync(token).ConfigureAwait(false); }
                    catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
                }
            }
            catch (RpcException ex) when (ex.StatusCode == StatusCode.Unauthenticated)
            {
                MarkAuthenticationFailed(session);
                try { await changed.WaitAsync(token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            }
            catch (Exception ex)
            {
                lock (_sessionGate)
                {
                    if (!ReferenceEquals(session, _session)) continue;
                    _connectionState = TelemetryConnectionState.Error;
                    ClearActionsLocked();
                    PublishLocked(TelemetrySnapshot.Empty);
                }
                StatusChanged?.Invoke();
                Log.Warn($"[Telemetry] Stream failed ({ex.GetType().Name}).");
                try { await Task.WhenAny(Task.Delay(TimeSpan.FromSeconds(5), _time, token), changed).ConfigureAwait(false); }
                catch (OperationCanceledException) when (token.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    private bool ProjectLocked(IReadOnlyDictionary<string, object?>? dynamicFrame = null)
    {
        if (_sourceSnapshot == null) return false;
        TelemetrySnapshot projected = _projection.Update(_sourceSnapshot, _time.GetUtcNow(), dynamicFrame);
        TelemetryConnectionState previous = _connectionState;
        _connectionState = _sourceSnapshot.Status switch
        {
            TelemetryStreamEventKind.Connecting => TelemetryConnectionState.Connecting,
            TelemetryStreamEventKind.Connected when _projection.IsFrozen => TelemetryConnectionState.Stale,
            TelemetryStreamEventKind.Connected => TelemetryConnectionState.Connected,
            TelemetryStreamEventKind.Faulted => TelemetryConnectionState.Error,
            _ => TelemetryConnectionState.Disconnected
        };
        PublishLocked(_connectionState == TelemetryConnectionState.Stale
            ? TelemetrySnapshot.Empty with { Catalog = _catalog } : projected);
        return previous != _connectionState;
    }

    private async Task MonitorHealthAsync(CancellationToken token)
    {
        using PeriodicTimer timer = new(TimeSpan.FromMilliseconds(500), _time);
        try
        {
            while (await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
            {
                bool changed;
                lock (_sessionGate)
                {
                    changed = _connectionState is TelemetryConnectionState.Connected or TelemetryConnectionState.Stale &&
                        ProjectLocked();
                }
                if (changed) StatusChanged?.Invoke();
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    private void ClearActionsLocked()
    {
        _dispatcher.Reset();
        _actions = null;
        _sourceActions = null;
        _lastActionStatus = null;
        _connectionGeneration++;
    }

    private void MarkAuthenticationFailed(ITelemetrySessionSource session, long? generation = null)
    {
        lock (_sessionGate)
        {
            if (!ReferenceEquals(session, _session) || generation is { } expected && expected != _connectionGeneration) return;
            _connectionState = TelemetryConnectionState.AuthenticationFailed;
            _nextConnectionAttempt = _time.GetUtcNow() + TimeSpan.FromSeconds(1);
            ClearActionsLocked();
            _projection.Reset();
            PublishLocked(TelemetrySnapshot.Empty);
            _sessionStop.Cancel();
        }
        StatusChanged?.Invoke();
    }

    private string? LoadPassphrase(SCChannel channel)
    {
        try { return TelemetryPassphrase.Parse(_passphraseStore.Load(channel))?.Value; }
        catch (ArgumentException)
        {
            Log.Warn("[Telemetry] Saved passphrase is invalid. Enter it again in the Control Panel.");
            return null;
        }
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Dispose()
    {
        if (_initializationService != null)
        {
            _initializationService.KeybindingsStateChanged -= OnChannelChanged;
        }
        _stop.Cancel();
        Task.WhenAll(_run, _health).GetAwaiter().GetResult();
        _passphraseUpdateGate.Wait();
        try
        {
            lock (_sessionGate)
            {
                foreach (Channel<TelemetrySnapshot> watcher in _watchers) watcher.Writer.TryComplete();
                _watchers.Clear();
            }
            _session.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        finally
        {
            _passphraseUpdateGate.Release();
            _passphraseUpdateGate.Dispose();
            _sessionStop.Dispose();
            _stop.Dispose();
        }
    }

    private static TelemetrySession CreateSession(string? passphrase) =>
        new(new StarCitizenTelemetryOptions { Passphrase = passphrase }, dynamicSchema: DynamicTelemetrySchema.Bundled);
}

internal enum TelemetryPassphraseSource
{
    None,
    Manual,
    GameProfile
}

internal enum TelemetryConnectionState
{
    Connecting,
    Connected,
    Disconnected,
    Error,
    AuthenticationFailed,
    Stale
}
