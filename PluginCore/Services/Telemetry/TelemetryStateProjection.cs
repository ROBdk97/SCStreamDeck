using ROBdk97.ScLocalTelemetry.Fields;
using ROBdk97.ScLocalTelemetry.Models;
using ROBdk97.ScLocalTelemetry.Streaming;
using SessionSnapshot = ROBdk97.ScLocalTelemetry.Streaming.TelemetrySnapshot;

namespace SCStreamDeck.Services.Telemetry;

internal sealed class TelemetryStateProjection
{
    private static readonly TimeSpan FreezeAfter = TimeSpan.FromSeconds(5);
    private GameTelemetry? _lastGame;
    private bool _legacyInGame;
    private DateTimeOffset? _lastProgress;
    private ulong? _sequence;
    private Content? _content;
    private readonly Dictionary<string, object?> _fieldSections = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _fieldTimes = new(StringComparer.Ordinal);
    private IReadOnlyDictionary<string, object?>? _fields;

    public bool IsFrozen { get; private set; }
    public TelemetryFieldCatalog Catalog { get; set; } = TelemetryFieldCatalog.Bundled;

    public TelemetrySnapshot Update(SessionSnapshot source, DateTimeOffset now,
        IReadOnlyDictionary<string, object?>? dynamicFrame = null)
    {
        if (source.Status is TelemetryStreamEventKind.Disconnected or TelemetryStreamEventKind.Connecting
            or TelemetryStreamEventKind.Faulted or TelemetryStreamEventKind.Unauthenticated)
        {
            Reset();
            return TelemetrySnapshot.Empty with { Catalog = Catalog };
        }

        bool actorReset = source.Events.Contains(GameEventType.ActorDead) ||
                          source.Events.Contains(GameEventType.ActorRespawn) ||
                          source.Events.Contains(GameEventType.ActorSpawn);
        if (source.Game != null)
            _lastGame = source.Game;
        if (actorReset)
            _legacyInGame = false;
        else if (source.Actor != null || source.Vehicle != null)
            _legacyInGame = true;

        bool inGame = _lastGame is { } game
            ? game.State == GameState.InGame && !game.MenuOpen
            : _legacyInGame;
        UpdateFreeze(source, now, inGame);

        return new TelemetrySnapshot(source.Vehicle, source.Actor, source.Turret, source.Weapons, source.ForceFeedback)
        {
            Header = source.Header,
            Game = source.Game,
            Life = source.Life,
            Fields = UpdateFields(source, dynamicFrame, now),
            Catalog = Catalog
        };
    }

    public void Reset()
    {
        _lastGame = null;
        _legacyInGame = false;
        _lastProgress = null;
        _sequence = null;
        _content = null;
        _fieldSections.Clear();
        _fieldTimes.Clear();
        _fields = null;
        IsFrozen = false;
    }

    private IReadOnlyDictionary<string, object?>? UpdateFields(
        SessionSnapshot source, IReadOnlyDictionary<string, object?>? dynamicFrame, DateTimeOffset now)
    {
        bool changed = dynamicFrame != null;
        if (dynamicFrame != null)
        {
            foreach ((string key, object? value) in dynamicFrame)
            {
                if (key is "events" or "$unknown") continue;
                _fieldSections[key] = value;
                if (key is not ("header" or "vehicle" or "weapons" or "actor" or "force_feedback" or "turret" or "game"))
                    _fieldTimes[key] = now;
            }
        }
        if (source.Header == null) changed |= _fieldSections.Remove("header");
        if (source.Vehicle == null) changed |= _fieldSections.Remove("vehicle");
        if (source.Weapons == null) changed |= _fieldSections.Remove("weapons");
        if (source.Actor == null) changed |= _fieldSections.Remove("actor");
        if (source.ForceFeedback == null) changed |= _fieldSections.Remove("force_feedback");
        if (source.Turret == null) changed |= _fieldSections.Remove("turret");
        if (source.Game == null) changed |= _fieldSections.Remove("game");
        foreach (string key in _fieldTimes.Where(pair => now - pair.Value >= TimeSpan.FromSeconds(3))
                     .Select(pair => pair.Key).ToArray())
        {
            _fieldTimes.Remove(key);
            changed |= _fieldSections.Remove(key);
        }
        if (changed)
            _fields = _fieldSections.Count == 0 ? null : Catalog.ReadValues(_fieldSections);
        return _fields;
    }

    private void UpdateFreeze(SessionSnapshot source, DateTimeOffset now, bool inGame)
    {
        if (!inGame)
        {
            _lastProgress = null;
            _sequence = null;
            _content = null;
            IsFrozen = false;
            return;
        }

        if (_lastProgress == null || now < _lastProgress.Value)
        {
            _lastProgress = now;
            _sequence = source.Header?.Sequence;
            _content = source.Header == null ? Content.From(source) : null;
        }
        else if (source.IsFrame)
        {
            if (source.Header is { } header)
            {
                if (_sequence == null || header.Sequence > _sequence.Value)
                    _lastProgress = now;
                _sequence = header.Sequence;
                _content = null;
            }
            else
            {
                Content content = Content.From(source);
                if (_content == null || _content != content)
                    _lastProgress = now;
                _content = content;
                _sequence = null;
            }
        }

        IsFrozen = now - _lastProgress.Value >= FreezeAfter;
    }

    private sealed record Content(
        VehicleTelemetry? Vehicle,
        WeaponsTelemetry? Weapons,
        ActorTelemetry? Actor,
        ForceFeedbackTelemetry? ForceFeedback,
        TurretTelemetry? Turret,
        GameTelemetry? Game)
    {
        public static Content From(SessionSnapshot source) =>
            new(source.Vehicle, source.Weapons, source.Actor, source.ForceFeedback, source.Turret, source.Game);
    }
}
