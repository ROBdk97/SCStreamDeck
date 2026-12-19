using FluentAssertions;
using ROBdk97.ScLocalTelemetry.Actions;
using ROBdk97.ScLocalTelemetry.Client;
using ROBdk97.ScLocalTelemetry.Dynamic;
using ROBdk97.ScLocalTelemetry.Streaming;
using ROBdk97.ScLocalTelemetry.Protocol;
using ROBdk97.ScLocalTelemetry.Fields;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Telemetry;
using Proto = Sc.Game.Telemetry.V1;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetrySdkIntegrationTests
{
    private static readonly GameToggle Lights = GameToggles.Known.Single(toggle => toggle.Id == "lights");
    private static readonly GameAction[] Actions =
    [
        new(Lights.OnAction, Lights.Category, false),
        new(Lights.OffAction, Lights.Category, false)
    ];

    [Fact]
    public async Task SdkCapturesReplayIntoTheRealPluginWithoutSendingGameActions()
    {
        await using MemoryStream capture = new();
        await TelemetryCapture.WriteFrameAsync(capture, Frame(1, "captured"));
        capture.Position = 0;
        List<Proto.TelemetryStreamResponse> replay = [];
        await foreach (Proto.TelemetryStreamResponse frame in TelemetryCapture.ReadAsync(capture)) replay.Add(frame);
        await using TelemetryMockServer server = await TelemetryMockServer.StartAsync(new()
        {
            Frames = replay,
            AfterFrames = TelemetryMockStreamEnd.Hang,
            Actions = Actions
        });
        using TelemetryService service = CreateService(server, new MemoryStore(null));
        await Eventually(() => service.Snapshot.Game?.GameMode == "captured");

        TelemetryCatalog.GetStat("field:actor.vitals.heart_rate", service.Snapshot).Should().Be("90.0 BPM");
        server.Counters.Triggers.Should().BeEmpty();
    }

    [Fact]
    public async Task FieldBindingsUseAdvertisedActionsForExplicitToggleAndCycleRequests()
    {
        const string cycle = "field:actor.state.operator_mode";
        string forward = TelemetryFieldCatalog.Bundled.Find("actor.state.operator_mode")!.CycleForward!;
        Proto.TelemetryStreamResponse frame = Frame(1, "flight");
        frame.Actor = Proto.ActorFrame.Parser.ParseJson("""{"state":{"operatorMode":1}}""");
        await using TelemetryMockServer server = await TelemetryMockServer.StartAsync(new()
        {
            Frames = [frame],
            AfterFrames = TelemetryMockStreamEnd.Hang,
            Actions = [.. Actions, new GameAction(forward, "Seat", false)]
        });
        using TelemetryService service = CreateService(server, new MemoryStore(null));
        await Eventually(() => service.Snapshot.Fields?.GetValueOrDefault("actor.state.operator_mode") != null);

        service.IsToggleAvailable("field:vehicle.state.lights_enabled").Should().BeTrue();
        (await service.SetToggleAsync("field:vehicle.state.lights_enabled", true, CancellationToken.None))
            .IsSuccess.Should().BeTrue();
        (await service.CycleFieldAsync(cycle, true, CancellationToken.None)).IsSuccess.Should().BeTrue();
        (await service.CycleFieldAsync(cycle, false, CancellationToken.None)).Status.Should().Be(ActionStatus.UnknownAction);
        server.Counters.Triggers.Select(trigger => trigger.ActionName).Should().Equal(Lights.OnAction, forward);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(999)]
    public async Task UnknownReportedModesCannotSendCycleActionsEvenWhenAdvertised(int ordinal)
    {
        string forward = TelemetryFieldCatalog.Bundled.Find("actor.state.operator_mode")!.CycleForward!;
        Proto.TelemetryStreamResponse frame = Frame(1, "flight");
        frame.Actor = Proto.ActorFrame.Parser.ParseJson($$"""{"state":{"operatorMode":{{ordinal}} } }""");
        await using TelemetryMockServer server = await TelemetryMockServer.StartAsync(new()
        {
            Frames = [frame],
            AfterFrames = TelemetryMockStreamEnd.Hang,
            Actions = [new GameAction(forward, "Seat", false)]
        });
        using TelemetryService service = CreateService(server, new MemoryStore(null));
        await Eventually(() => service.Snapshot.Game?.GameMode == "flight" && service.ActionsAvailable == true);

        (await service.CycleFieldAsync("field:actor.state.operator_mode", true, CancellationToken.None))
            .Status.Should().Be(ActionStatus.Unknown);
        server.Counters.Triggers.Should().BeEmpty();
    }

    [Fact]
    public async Task UsesSessionDiscoveryAndCoalescesRejectedActionsOverRealGrpc()
    {
        await using TelemetryMockServer server = await TelemetryMockServer.StartAsync(new()
        {
            Passphrase = "test-credential",
            Frames = [Frame(1, "flight")],
            AfterFrames = TelemetryMockStreamEnd.Hang,
            Actions = Actions,
            TriggerResult = ActionStatus.RateLimited
        });
        using TelemetryService service = CreateService(server, new MemoryStore("test-credential"));
        await Eventually(() => service.IsToggleAvailable("lights") == true);

        ActionResult first = await service.SetToggleAsync("lights", true, CancellationToken.None);
        ActionResult duplicate = await service.SetToggleAsync("lights", true, CancellationToken.None);

        first.Status.Should().Be(ActionStatus.RateLimited);
        duplicate.Should().Be(first);
        service.LastActionStatus.Should().Be(ActionStatus.RateLimited);
        server.Counters.DiscoveryCalls.Should().ContainSingle();
        server.Counters.Triggers.Should().ContainSingle().Which.ActionName.Should().Be(Lights.OnAction);
        await Eventually(() => TelemetryCatalog.GetStat("field:actor.vitals.heart_rate", service.Snapshot) == "90.0 BPM");
        TelemetryCatalog.GetStat("Actor.Vitals.HeartRate", service.Snapshot).Should().Be("90");
    }

    [Fact]
    public async Task RotatedCredentialsPauseTheSessionUntilTheNewPassphraseIsSaved()
    {
        TelemetryMockOptions options = new()
        {
            Passphrase = "first-test-credential",
            Frames = [Frame(1, "flight")],
            AfterFrames = TelemetryMockStreamEnd.Hang,
            Actions = Actions
        };
        await using TelemetryMockServer server = await TelemetryMockServer.StartAsync(options);
        MemoryStore store = new(options.Passphrase);
        using TelemetryService service = CreateService(server, store);
        await Eventually(() => service.IsToggleAvailable("lights") == true);

        server.Configure(options with { Passphrase = "second-test-credential" });
        await Eventually(() => service.ConnectionState == TelemetryConnectionState.AuthenticationFailed);

        service.ActionsAvailable.Should().BeNull();
        service.Snapshot.Should().Be(SCStreamDeck.Services.Telemetry.TelemetrySnapshot.Empty);
        long rejected = server.Counters.RejectedCalls;
        await Task.Delay(150);
        server.Counters.RejectedCalls.Should().Be(rejected);

        await service.SetPassphraseAsync(SCChannel.Live, " second-test-credential\r\n");
        await Eventually(() => service.IsToggleAvailable("lights") == true);
        store.Load(SCChannel.Live).Should().Be("second-test-credential");
        server.Counters.DiscoveryCalls.Should().HaveCount(2);
        server.Counters.Triggers.Should().BeEmpty();
    }

    [Fact]
    public async Task ReconnectionReplacesTheAdvertisedActionsAndPreservesLifeCounters()
    {
        Proto.TelemetryStreamResponse first = Frame(1, "first");
        first.Events = new Proto.EventsFrame
        {
            Events = { new Proto.GameEvent { Type = Proto.GameEvent.Types.GameEventType.ActorDead } }
        };
        TelemetryMockOptions options = new()
        {
            Frames = [first, Frame(2, "first")],
            FrameInterval = TimeSpan.FromMilliseconds(300),
            AfterFrames = TelemetryMockStreamEnd.Abort,
            Actions = Actions
        };
        await using TelemetryMockServer server = await TelemetryMockServer.StartAsync(options);
        using TelemetryService service = CreateService(server, new MemoryStore(null));
        await Eventually(() => service.IsToggleAvailable("lights") == true);
        server.Configure(options with
        {
            Frames = [Frame(3, "second")],
            FrameInterval = TimeSpan.FromMilliseconds(20),
            AfterFrames = TelemetryMockStreamEnd.Hang,
            Actions = [Actions[0]]
        });

        await Eventually(() => service.Snapshot.Game?.GameMode == "second");

        service.IsToggleAvailable("lights").Should().BeFalse();
        TelemetryCatalog.GetStat("Life.Sequence", service.Snapshot).Should().Be("1");
        TelemetryCatalog.GetStat("Life.Last", service.Snapshot).Should().Be("Died");
        (await service.SetToggleAsync("lights", false, CancellationToken.None)).Status.Should().Be(ActionStatus.UnknownAction);
        server.Counters.DiscoveryCalls.Should().HaveCount(2);
        server.Counters.Triggers.Should().BeEmpty();
    }

    [Fact]
    public async Task MissingDiscoveryStillAllowsStatsWithoutEnablingActions()
    {
        await using TelemetryMockServer server = await TelemetryMockServer.StartAsync(new()
        {
            DiscoveryFailure = Grpc.Core.StatusCode.Unimplemented,
            Frames = [Frame(1, "flight")],
            AfterFrames = TelemetryMockStreamEnd.Hang
        });
        using TelemetryService service = CreateService(server, new MemoryStore(null));

        await Eventually(() => service.Snapshot.Game?.GameMode == "flight");

        service.ConnectionState.Should().Be(TelemetryConnectionState.Connected);
        service.ActionsAvailable.Should().BeNull();
        (await service.SetToggleAsync("lights", true, CancellationToken.None)).Status.Should().Be(ActionStatus.Unknown);
        server.Counters.Triggers.Should().BeEmpty();
    }

    private static TelemetryService CreateService(TelemetryMockServer server, MemoryStore store) =>
        new(store, SCChannel.Live, passphrase => new TelemetrySession(new StarCitizenTelemetryOptions
        {
            Address = server.Address,
            Passphrase = passphrase,
            RetryDelay = TimeSpan.FromMilliseconds(50),
            RetryJitter = 0
        }, dynamicSchema: DynamicTelemetrySchema.Bundled));

    private static Proto.TelemetryStreamResponse Frame(ulong sequence, string mode) => new()
    {
        Header = new Proto.FrameHeader { Sequence = sequence },
        Game = new Proto.GameFrame { State = Proto.GameState.InGame, GameMode = mode },
        Actor = new Proto.ActorFrame { Vitals = new Proto.ActorVitals { HeartRate = 90 } }
    };

    private static async Task Eventually(Func<bool> condition)
    {
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(8));
        while (!condition()) await Task.Delay(10, timeout.Token);
    }

    private sealed class MemoryStore(string? value) : ITelemetryPassphraseStore
    {
        public string? Load(SCChannel channel) => value;
        public void Save(SCChannel channel, string? passphrase) => value = passphrase;
    }
}
