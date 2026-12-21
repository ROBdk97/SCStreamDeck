using FluentAssertions;
using Google.Protobuf;
using Google.Protobuf.Reflection;
using ROBdk97.ScLocalTelemetry.Actions;
using ROBdk97.ScLocalTelemetry.Client;
using ROBdk97.ScLocalTelemetry.Dynamic;
using ROBdk97.ScLocalTelemetry.Fields;
using ROBdk97.ScLocalTelemetry.Protocol;
using ROBdk97.ScLocalTelemetry.Streaming;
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
    public async Task RuntimeSchemaDisplaysNewFieldsAndFollowsChannelAndPassphraseChanges()
    {
        DynamicTelemetrySchema live = RuntimeSchema("future_live");
        DynamicTelemetrySchema ptu = RuntimeSchema("future_ptu");
        using MemoryStream data = new();
        using (CodedOutputStream wire = new(data, leaveOpen: true))
        {
            wire.WriteTag(500, WireFormat.WireType.LengthDelimited);
            wire.WriteString("new value");
        }
        Proto.TelemetryStreamResponse frame = Proto.TelemetryStreamResponse.Parser.ParseFrom(data.ToArray());
        await using TelemetryMockServer server = await TelemetryMockServer.StartAsync(new()
        {
            Frames = [frame],
            AfterFrames = TelemetryMockStreamEnd.Hang
        });
        List<SCChannel> loads = [];
        using TelemetryService service = new(new MemoryStore(null), SCChannel.Live,
            passphrase => new TelemetrySessionSource(new TelemetrySession(
                new StarCitizenTelemetryOptions { Address = server.Address, Passphrase = passphrase })),
            loadSchema: (channel, token) =>
            {
                token.ThrowIfCancellationRequested();
                lock (loads) loads.Add(channel);
                return Task.FromResult(channel == SCChannel.Live ? live : ptu);
            });

        await Eventually(() => TelemetryCatalog.GetStat("field:future_live", service.Snapshot) == "new value");
        service.StatOptions.Should().Contain(option => option.Value == "field:future_live");
        service.StatOptions.Should().Contain(option => option.Value == "Vehicle.Flight.Instruments.Speed");
        TelemetryCatalog.GetStat("field:future_ptu", service.Snapshot).Should().Be("--");

        await service.SetChannelAsync(SCChannel.Ptu);
        await Eventually(() => TelemetryCatalog.GetStat("field:future_ptu", service.Snapshot) == "new value");
        service.StatOptions.Should().NotContain(option => option.Value == "field:future_live");
        service.StatOptions.Should().Contain(option => option.Value == "field:future_ptu");

        await service.SetPassphraseAsync(SCChannel.Ptu, "new-passphrase");
        await Eventually(() => TelemetryCatalog.GetStat("field:future_ptu", service.Snapshot) == "new value");
        lock (loads) loads.Should().ContainInOrder(SCChannel.Live, SCChannel.Ptu, SCChannel.Ptu);
    }

    [Fact]
    public async Task NewNestedRuntimeFieldIsDisplayedAndExpiresWithItsSection()
    {
        int actorNumber = Proto.TelemetryStreamResponse.Descriptor.FindFieldByName("actor").FieldNumber;
        DynamicTelemetrySchema schema = LoadSchema(new FileDescriptorProto
        {
            Name = "sc/game/telemetry/v1/runtime_nested.proto",
            Package = "sc.game.telemetry.v1",
            Syntax = "proto3",
            MessageType =
            {
                new DescriptorProto
                {
                    Name = "TelemetryStreamResponse",
                    Field =
                    {
                        new FieldDescriptorProto { Name = "actor", Number = actorNumber,
                            Label = FieldDescriptorProto.Types.Label.Optional,
                            Type = FieldDescriptorProto.Types.Type.Message, TypeName = ".sc.game.telemetry.v1.ActorFrame" }
                    }
                },
                new DescriptorProto
                {
                    Name = "ActorFrame",
                    Field =
                    {
                        new FieldDescriptorProto { Name = "new_reading", Number = 500,
                            Label = FieldDescriptorProto.Types.Label.Optional, Type = FieldDescriptorProto.Types.Type.String }
                    }
                }
            }
        });
        using MemoryStream data = new();
        using (CodedOutputStream wire = new(data, leaveOpen: true))
        {
            wire.WriteTag(500, WireFormat.WireType.LengthDelimited);
            wire.WriteString("nested");
        }
        Proto.TelemetryStreamResponse frame = new() { Actor = Proto.ActorFrame.Parser.ParseFrom(data.ToArray()) };
        await using TelemetryMockServer server = await TelemetryMockServer.StartAsync(new()
        {
            Frames = [frame],
            AfterFrames = TelemetryMockStreamEnd.Hang
        });
        using TelemetryService service = new(new MemoryStore(null), SCChannel.Live,
            passphrase => new TelemetrySessionSource(new TelemetrySession(
                new StarCitizenTelemetryOptions { Address = server.Address, Passphrase = passphrase })),
            loadSchema: (_, _) => Task.FromResult(schema));
        await Eventually(() => TelemetryCatalog.GetStat("field:actor.new_reading", service.Snapshot) == "nested");
        service.Snapshot.Actor.Should().NotBeNull();
        await Eventually(() => TelemetryCatalog.GetStat("field:actor.new_reading", service.Snapshot) == "--");
    }

    [Fact]
    public void RuntimeSchemaFieldsUseGenericDisplayAndBundledFallbackKeepsKnownFields()
    {
        DynamicTelemetrySchema schema = RuntimeSchema("speed");
        TelemetryFieldCatalog catalog = new(schema);
        SCStreamDeck.Services.Telemetry.TelemetrySnapshot snapshot = SCStreamDeck.Services.Telemetry.TelemetrySnapshot.Empty with
        {
            Catalog = catalog,
            Fields = new Dictionary<string, object?> { ["speed"] = 42f }
        };
        TelemetryCatalog.GetStats(catalog).Should().Contain(option => option.Value == "field:speed");
        TelemetryCatalog.GetStat("field:speed", snapshot).Should().Be("42.0");
        TelemetryCatalog.GetStat("field:missing", snapshot).Should().Be("--");
        TelemetryFieldCatalog bytesCatalog = new(RuntimeSchema("payload"));
        var bytesSnapshot = snapshot with
        {
            Catalog = bytesCatalog,
            Fields = new Dictionary<string, object?> { ["payload"] = new byte[] { 0x01, 0xAF } }
        };
        TelemetryCatalog.GetStat("field:payload", bytesSnapshot).Should().Be("01AF");

        DynamicTelemetrySchema fallback = DynamicTelemetrySchema.FromExecutable(
            Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "StarCitizen.exe"));
        fallback.IsFallback.Should().BeTrue();
        TelemetryCatalog.GetStats(new TelemetryFieldCatalog(fallback))
            .Should().Contain(option => option.Value == "field:actor.vitals.heart_rate");
    }

    [Fact]
    public void UnknownTopLevelSectionsExpireAndAreClearedOnDisconnect()
    {
        TelemetryStateProjection projection = new() { Catalog = new TelemetryFieldCatalog(RuntimeSchema("future_live")) };
        DateTimeOffset now = DateTimeOffset.UtcNow;
        ROBdk97.ScLocalTelemetry.Streaming.TelemetrySnapshot source = new(
            TelemetryStreamEventKind.Connected, null, now, null, null, null, null, null,
            ROBdk97.ScLocalTelemetry.Models.ValueList<ROBdk97.ScLocalTelemetry.Models.GameEventType>.Empty)
        { IsFrame = true };
        var first = projection.Update(source, now,
            new Dictionary<string, object?> { ["future_live"] = "value" });
        TelemetryCatalog.GetStat("field:future_live", first).Should().Be("value");
        var retained = projection.Update(source with { IsFrame = false }, now.AddSeconds(2));
        TelemetryCatalog.GetStat("field:future_live", retained).Should().Be("value");
        var expired = projection.Update(source with { IsFrame = false }, now.AddSeconds(3));
        TelemetryCatalog.GetStat("field:future_live", expired).Should().Be("--");
        projection.Update(source, now.AddSeconds(4), new Dictionary<string, object?> { ["future_live"] = "new" });
        var disconnected = projection.Update(source with { Status = TelemetryStreamEventKind.Disconnected }, now.AddSeconds(5));
        TelemetryCatalog.GetStat("field:future_live", disconnected).Should().Be("--");
    }

    private static DynamicTelemetrySchema RuntimeSchema(string name)
    {
        return LoadSchema(new FileDescriptorProto
        {
            Name = "sc/game/telemetry/v1/runtime_test.proto",
            Package = "sc.game.telemetry.v1",
            Syntax = "proto3",
            MessageType =
            {
                new DescriptorProto
                {
                    Name = "TelemetryStreamResponse",
                    Field =
                    {
                        new FieldDescriptorProto
                        {
                            Name = name,
                            Number = 500,
                            Label = FieldDescriptorProto.Types.Label.Optional,
                            Type = name switch
                            {
                                "speed" => FieldDescriptorProto.Types.Type.Float,
                                "payload" => FieldDescriptorProto.Types.Type.Bytes,
                                _ => FieldDescriptorProto.Types.Type.String
                            }
                        }
                    }
                }
            }
        });
    }

    private static DynamicTelemetrySchema LoadSchema(FileDescriptorProto descriptor)
    {
        string file = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(file, descriptor.ToByteArray());
            DynamicTelemetrySchema schema = DynamicTelemetrySchema.FromExecutable(file);
            schema.IsFallback.Should().BeFalse(schema.FallbackReason);
            return schema;
        }
        finally { File.Delete(file); }
    }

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
