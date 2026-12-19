using FluentAssertions;
using ROBdk97.ScLocalTelemetry.Models;
using ROBdk97.ScLocalTelemetry.Streaming;
using SCStreamDeck.Services.Telemetry;
using SessionSnapshot = ROBdk97.ScLocalTelemetry.Streaming.TelemetrySnapshot;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryStateProjectionTests
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly GameTelemetry InGame = new(GameState.InGame, false, "", null);
    private static readonly ContractTelemetry Details = new("id", "title", "giver", null, 0, 1, null);
    private readonly TelemetryStateProjection _projection = new();

    [Fact]
    public void SchemaFieldsRetainPartialSectionsButNeverRestoreExpiredOrDisconnectedData()
    {
        SessionSnapshot actor = Snapshot(Actor(null, null));
        var first = _projection.Update(actor, Start, new Dictionary<string, object?>
        {
            ["actor"] = new Dictionary<string, object?>
            {
                ["vitals"] = new Dictionary<string, object?> { ["heart_rate"] = 90f }
            }
        });
        var withGame = _projection.Update(actor with { Game = InGame }, Start.AddSeconds(1),
            new Dictionary<string, object?>
            {
                ["game"] = new Dictionary<string, object?> { ["game_mode"] = "flight" }
            });

        TelemetryCatalog.GetStat("field:actor.vitals.heart_rate", withGame).Should().Be("90.0 BPM");
        TelemetryCatalog.GetStat("field:game.game_mode", first).Should().Be("--");
        var expired = _projection.Update(actor with { Actor = null, Game = InGame }, Start.AddSeconds(2));
        TelemetryCatalog.GetStat("field:actor.vitals.heart_rate", expired).Should().Be("--");
        TelemetryCatalog.GetStat("field:game.game_mode", expired).Should().Be("flight");
        TelemetryCatalog.GetStat("field:actor.vitals.heart_rate", first).Should().Be("90.0 BPM");

        _projection.Update(actor with { Status = TelemetryStreamEventKind.Disconnected }, Start.AddSeconds(3));
        var reconnected = _projection.Update(actor, Start.AddSeconds(4));
        TelemetryCatalog.GetStat("field:actor.vitals.heart_rate", reconnected).Should().Be("--");
    }

    [Fact]
    public void PreservesLibrarySectionsAndMetadata()
    {
        SessionSnapshot initial = Snapshot(Actor(1, Details)) with
        {
            Vehicle = new("ship", "", "", VehicleType.Spaceship, true, null, null, null, null, null, 0, null),
            Weapons = new(null, 0, "", ValueList<Weapon>.Empty, ValueList<Countermeasure>.Empty),
            Turret = new(true),
            ForceFeedback = new(null, null, 1, 2),
            Header = new(1, 123),
            Game = InGame
        };
        var result = _projection.Update(initial, Start);

        result.Actor!.State!.TrackedContract!.Details.Should().BeSameAs(Details);
        result.Actor.Should().BeSameAs(initial.Actor);
        result.Vehicle.Should().BeSameAs(initial.Vehicle);
        result.Weapons.Should().BeSameAs(initial.Weapons);
        result.Turret.Should().BeSameAs(initial.Turret);
        result.ForceFeedback.Should().BeSameAs(initial.ForceFeedback);
        result.Header.Should().BeSameAs(initial.Header);
        result.Game.Should().BeSameAs(initial.Game);
    }

    [Theory]
    [InlineData(GameEventType.ActorDead)]
    [InlineData(GameEventType.ActorRespawn)]
    [InlineData(GameEventType.ActorSpawn)]
    public void LifecycleEventsClearLegacyFreezeContext(GameEventType gameEvent)
    {
        _projection.Update(Snapshot(Actor(1, Details)), Start);
        _projection.Update(Snapshot(null) with { Events = new([gameEvent]) }, Start.AddSeconds(6));
        _projection.Update(Snapshot(null), Start.AddSeconds(30));
        _projection.IsFrozen.Should().BeFalse();
    }

    [Fact]
    public void RepeatedSequenceFreezesAndAdvancingSequenceRecovers()
    {
        SessionSnapshot frame = Snapshot(Actor(null, null)) with { Game = InGame, Header = new(42, 0) };
        _projection.Update(frame, Start);
        _projection.Update(frame with { Header = new(42, 999) }, Start.AddMilliseconds(4999));
        _projection.IsFrozen.Should().BeFalse();
        _projection.Update(frame, Start.AddSeconds(5));
        _projection.IsFrozen.Should().BeTrue();

        _projection.Update(frame with { Header = new(43, 0) }, Start.AddSeconds(6));
        _projection.IsFrozen.Should().BeFalse();
        _projection.Update(frame with { Header = new(43, 0), IsFrame = false }, Start.AddSeconds(11));
        _projection.IsFrozen.Should().BeTrue();
        _projection.Update(frame with { Status = TelemetryStreamEventKind.Disconnected }, Start.AddSeconds(12));
        _projection.IsFrozen.Should().BeFalse();
    }

    [Fact]
    public void HeaderlessFramesUseValueEqualityAndRecoverOnContentChange()
    {
        SessionSnapshot frame = Snapshot(Actor(null, null)) with { Game = InGame };
        _projection.Update(frame, Start);
        _projection.Update(frame with { Actor = Actor(null, null) }, Start.AddSeconds(5));
        _projection.IsFrozen.Should().BeTrue();

        _projection.Update(frame with { Actor = Actor(1, Details) }, Start.AddSeconds(6));
        _projection.IsFrozen.Should().BeFalse();
        _projection.Update(frame with { Actor = Actor(1, Details) }, Start.AddSeconds(11));
        _projection.IsFrozen.Should().BeTrue();
    }

    [Theory]
    [InlineData(GameState.FrontEnd, false)]
    [InlineData(GameState.Loading, false)]
    [InlineData(GameState.Unknown, false)]
    [InlineData(GameState.InGame, true)]
    public void MenusAndNonGameStatesNeverFreeze(GameState state, bool menuOpen)
    {
        SessionSnapshot frame = Snapshot(Actor(null, null)) with { Game = new(state, menuOpen, "", null), Header = new(1, 0) };
        _projection.Update(frame, Start);
        _projection.Update(frame, Start.AddSeconds(30));
        _projection.IsFrozen.Should().BeFalse();

        _projection.Update(frame with { Game = InGame }, Start.AddSeconds(31));
        _projection.IsFrozen.Should().BeFalse();
        _projection.Update(frame with { Game = InGame }, Start.AddSeconds(36));
        _projection.IsFrozen.Should().BeTrue();
    }

    [Fact]
    public void ExpiryDoesNotRestoreSectionsOrEraseFreezeContext()
    {
        SessionSnapshot frame = Snapshot(Actor(1, Details)) with { Game = InGame, Header = new(1, 0) };
        _projection.Update(frame, Start);
        var expired = _projection.Update(frame with { Actor = null, Game = null, IsFrame = false }, Start.AddSeconds(5));

        expired.Actor.Should().BeNull();
        expired.Game.Should().BeNull();
        _projection.IsFrozen.Should().BeTrue();
    }

    [Fact]
    public void LegacyGameFallbackRequiresActorOrVehicleAndResetClearsFrozenState()
    {
        SessionSnapshot empty = Snapshot(null) with { Header = new(1, 0) };
        _projection.Update(empty, Start);
        _projection.Update(empty, Start.AddSeconds(10));
        _projection.IsFrozen.Should().BeFalse();
        SessionSnapshot active = empty with { Actor = Actor(null, null) };
        _projection.Update(active, Start.AddSeconds(11));
        _projection.Update(active, Start.AddSeconds(16));
        _projection.IsFrozen.Should().BeTrue();
        _projection.Reset();
        _projection.IsFrozen.Should().BeFalse();
        _projection.Update(empty, Start.AddSeconds(20));
        _projection.Update(empty, Start.AddSeconds(30));
        _projection.IsFrozen.Should().BeFalse();
    }

    private static ActorTelemetry Actor(uint? revision, ContractTelemetry? details) =>
        new(null, new ActorStatus(LocomotionState.OnFoot, CrewRole.Unknown, "", 0)
        {
            TrackedContract = revision is { } value ? new(value, details) : null
        }, null);

    private static SessionSnapshot Snapshot(ActorTelemetry? actor) =>
        new(TelemetryStreamEventKind.Connected, null, Start, null, null, actor, null, null,
            ValueList<GameEventType>.Empty) { IsFrame = true };
}
