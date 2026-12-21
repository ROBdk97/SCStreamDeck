using System.Runtime.CompilerServices;
using System.Threading.Channels;
using FluentAssertions;
using Grpc.Core;
using Moq;
using ROBdk97.ScLocalTelemetry;
using ROBdk97.ScLocalTelemetry.Actions;
using ROBdk97.ScLocalTelemetry.Client;
using ROBdk97.ScLocalTelemetry.Dynamic;
using ROBdk97.ScLocalTelemetry.Models;
using ROBdk97.ScLocalTelemetry.Streaming;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Telemetry;
using SessionSnapshot = ROBdk97.ScLocalTelemetry.Streaming.TelemetrySnapshot;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetrySessionBehaviorTests
{
    [Fact]
    public async Task ChangingChannelCancelsPendingSchemaLoadBeforeStartingTheOldSession()
    {
        FakeSource first = new();
        FakeSource second = new();
        TaskCompletionSource loading = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<DynamicTelemetrySchema> blocked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int created = 0;
        using TelemetryService service = new(new MemoryStore(), SCChannel.Live, _ => ++created == 1 ? first : second,
            loadSchema: async (channel, token) =>
            {
                if (channel != SCChannel.Live) return DynamicTelemetrySchema.Bundled;
                loading.TrySetResult();
                return await blocked.Task.WaitAsync(token);
            });

        await loading.Task.WaitAsync(TimeSpan.FromSeconds(4));
        first.StartCount.Should().Be(0);
        await service.SetChannelAsync(SCChannel.Ptu);
        await second.Started.Task.WaitAsync(TimeSpan.FromSeconds(4));
        first.StartCount.Should().Be(0);
        first.Schema.Should().BeNull();
        second.Schema.Should().BeSameAs(DynamicTelemetrySchema.Bundled);
    }

    [Fact]
    public async Task OneShotEmoteRequiresDiscoveryAndSendsExactlyOneRequestWithoutHold()
    {
        const string emote = "emote_wave";
        FakeSource source = new();
        source.ClientMock.Setup(client => client.TriggerActionAsync(emote, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActionResult(ActionStatus.Ok, ""));
        using TelemetryService service = new(new MemoryStore(), SCChannel.Live, _ => source);
        service.IsActionAvailable(emote).Should().BeNull();
        service.GetAvailableActionNames().Should().BeEmpty();
        (await service.TriggerActionAsync(emote, default)).Status.Should().Be(ActionStatus.Unknown);
        source.ClientMock.Verify(client => client.TriggerActionAsync(
            It.IsAny<string>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()), Times.Never);

        source.Emit(Connected("on-foot") with
        {
            Actions = new ValueList<GameAction>([new GameAction(emote, "player_emotes", false)])
        });
        await Eventually(() => service.IsActionAvailable(emote) == true);

        service.GetAvailableActionNames().Should().Equal(emote);
        service.GetActionOptions("future_action").Should().Contain(option => option.Value == "future_action");
        service.IsActionAvailable("emote_dance").Should().BeFalse();
        (await service.TriggerActionAsync("emote_dance", default))
            .Status.Should().Be(ActionStatus.UnknownAction);
        (await service.TriggerActionAsync(emote, default)).Status.Should().Be(ActionStatus.Ok);
        service.LastActionStatus.Should().Be(ActionStatus.Ok);
        source.ClientMock.Verify(client => client.TriggerActionAsync(emote, null, It.IsAny<CancellationToken>()), Times.Once);
        source.ClientMock.Verify(client => client.GetActionsAsync(It.IsAny<CancellationToken>()), Times.Never);

        source.Emit(Connected("on-foot") with { Status = TelemetryStreamEventKind.Disconnected, Actions = null });
        await Eventually(() => service.ConnectionState == TelemetryConnectionState.Disconnected);
        service.GetAvailableActionNames().Should().BeEmpty();
        (await service.TriggerActionAsync(emote, default)).Status.Should().Be(ActionStatus.Unknown);
        source.ClientMock.Verify(client => client.TriggerActionAsync(
            It.IsAny<string>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(ActionStatus.MapInactive)]
    [InlineData(ActionStatus.Filtered)]
    [InlineData(ActionStatus.RateLimited)]
    public async Task OneShotPreservesGameRejectionsWithoutRetry(ActionStatus status)
    {
        const string emote = "emote_salute";
        FakeSource source = new();
        source.ClientMock.Setup(client => client.TriggerActionAsync(emote, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActionResult(status, ""));
        using TelemetryService service = new(new MemoryStore(), SCChannel.Live, _ => source);
        source.Emit(Connected("on-foot") with
        {
            Actions = new ValueList<GameAction>([new GameAction(emote, "player_emotes", false)])
        });
        await Eventually(() => service.IsActionAvailable(emote) == true);

        (await service.TriggerActionAsync(emote, default)).Status.Should().Be(status);
        service.LastActionStatus.Should().Be(status);
        source.ClientMock.Verify(client => client.TriggerActionAsync(
            It.IsAny<string>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task OneShotAvailabilityIsClearedWhenTheChannelChanges()
    {
        const string emote = "emote_wave";
        FakeSource first = new();
        FakeSource second = new();
        int created = 0;
        using TelemetryService service = new(new MemoryStore(), SCChannel.Live, _ => ++created == 1 ? first : second);
        first.Emit(Connected("on-foot") with
        {
            Actions = new ValueList<GameAction>([new GameAction(emote, "player_emotes", false)])
        });
        await Eventually(() => service.IsActionAvailable(emote) == true);

        await service.SetChannelAsync(SCChannel.Ptu);

        service.IsActionAvailable(emote).Should().BeNull();
        (await service.TriggerActionAsync(emote, default)).Status.Should().Be(ActionStatus.Unknown);
        first.ClientMock.Verify(client => client.TriggerActionAsync(
            It.IsAny<string>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()), Times.Never);
        second.ClientMock.Verify(client => client.TriggerActionAsync(
            It.IsAny<string>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GameProfileCredentialIsChannelSpecificAndManualOverrideWinsUntilCleared()
    {
        MemoryStore store = new();
        List<string?> sessions = [];
        using TelemetryService service = new(store, SCChannel.Live, value =>
        {
            sessions.Add(value);
            return new FakeSource();
        }, readProfilePassphrase: channel => Task.FromResult<string?>(channel == SCChannel.Live ? "live-profile" : "ptu-profile"));

        await service.SetChannelAsync(SCChannel.Live);
        sessions[^1].Should().Be("live-profile");
        service.PassphraseSource.Should().Be(TelemetryPassphraseSource.GameProfile);
        store.Load(SCChannel.Live).Should().BeNull();

        await service.SetPassphraseAsync(SCChannel.Live, "override");
        await service.SetChannelAsync(SCChannel.Ptu);
        sessions[^1].Should().Be("ptu-profile");
        await service.SetChannelAsync(SCChannel.Live);
        sessions[^1].Should().Be("override");
        service.PassphraseSource.Should().Be(TelemetryPassphraseSource.Manual);

        await service.SetPassphraseAsync(SCChannel.Live, null);
        sessions[^1].Should().Be("live-profile");
        service.PassphraseSource.Should().Be(TelemetryPassphraseSource.GameProfile);
    }

    [Fact]
    public async Task RetryRereadsChangedProfileButDoesNotRecreateAnUnchangedSession()
    {
        string profile = "first";
        List<string?> sessions = [];
        using TelemetryService service = new(new MemoryStore(), SCChannel.Live, value =>
        {
            sessions.Add(value);
            return new FakeSource();
        }, readProfilePassphrase: _ => Task.FromResult<string?>(profile));

        await service.SetChannelAsync(SCChannel.Live);
        await service.SetChannelAsync(SCChannel.Live);
        sessions.Should().Equal(null, "first");
        profile = "second";
        await service.RefreshPassphraseAsync(SCChannel.Ptu);
        sessions.Should().Equal(null, "first");
        await service.RefreshPassphraseAsync(SCChannel.Live);
        sessions.Should().Equal(null, "first", "second");
    }

    [Fact]
    public async Task RetryNowTargetsOnlyTheCurrentChannelAndCannotBypassAuthenticationFailure()
    {
        FakeSource source = new();
        using TelemetryService service = new(new MemoryStore(), SCChannel.Live, _ => source);
        await source.Started.Task.WaitAsync(TimeSpan.FromSeconds(4));
        service.ReconnectNow(SCChannel.Ptu).Should().BeFalse();
        source.ReconnectCount.Should().Be(0);
        service.ReconnectNow(SCChannel.Live).Should().BeTrue();
        source.ReconnectCount.Should().Be(1);

        source.Emit(Connected("flight"));
        await Eventually(() => service.ConnectionState == TelemetryConnectionState.Connected);
        service.ReconnectNow(SCChannel.Live).Should().BeFalse();
        source.ReconnectCount.Should().Be(1);

        source.Fail(new RpcException(new Status(StatusCode.Unauthenticated, "rejected")));
        await Eventually(() => service.ConnectionState == TelemetryConnectionState.AuthenticationFailed);
        service.ReconnectNow(SCChannel.Live).Should().BeFalse();
        source.ReconnectCount.Should().Be(1);
    }

    [Theory]
    [InlineData("  test-passphrase \r\n", "test-passphrase")]
    [InlineData(" ", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public async Task SavedPassphrasesAreNormalizedBeforeStorageAndConnection(string? input, string? expected)
    {
        MemoryStore store = new();
        string? configured = null;
        using TelemetryService service = new(store, SCChannel.Live, value =>
        {
            configured = value;
            return new FakeSource();
        });

        await service.SetPassphraseAsync(SCChannel.Live, input);

        store.Load(SCChannel.Live).Should().Be(expected);
        configured.Should().Be(expected);
    }

    [Theory]
    [InlineData("test\u00e9")]
    [InlineData("test\nphrase")]
    [InlineData("test\u007f")]
    public async Task InvalidPassphrasesDoNotReplaceStoredCredentialsOrTheConnection(string input)
    {
        MemoryStore store = new();
        store.Save(SCChannel.Live, "original");
        using TelemetryService service = new(store, SCChannel.Live, _ => new FakeSource());
        ITelemetryClient original = service.Client;

        Func<Task> save = () => service.SetPassphraseAsync(SCChannel.Live, input);
        await save.Should().ThrowAsync<ArgumentException>();

        store.Load(SCChannel.Live).Should().Be("original");
        service.Client.Should().BeSameAs(original);
    }

    [Fact]
    public async Task PassphraseLengthLimitAppliesAfterTrimming()
    {
        MemoryStore store = new();
        using TelemetryService service = new(store, SCChannel.Live, _ => new FakeSource());
        await service.SetPassphraseAsync(SCChannel.Live, $" {new string('x', 128)} ");
        Func<Task> save = () => service.SetPassphraseAsync(SCChannel.Live, new string('x', 129));
        await save.Should().ThrowAsync<ArgumentException>();
        store.Load(SCChannel.Live).Should().HaveLength(128);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RejectedCredentialsPauseReconnectionUntilTheyChange(bool terminalException)
    {
        FakeSource rejected = new();
        if (terminalException)
            rejected.Fail(new RpcException(new Status(StatusCode.Unauthenticated, "Rejected")));
        else
            rejected.Emit(Connected("rejected") with { Status = TelemetryStreamEventKind.Unauthenticated });
        FakeSource replacement = new();
        int created = 0;
        using TelemetryService service = new(new MemoryStore(), SCChannel.Live,
            _ => ++created == 1 ? rejected : replacement);

        await Eventually(() => service.ConnectionState == TelemetryConnectionState.AuthenticationFailed);
        rejected.StartCount.Should().Be(1);
        service.Snapshot.Should().Be(SCStreamDeck.Services.Telemetry.TelemetrySnapshot.Empty);

        await service.SetPassphraseAsync(SCChannel.Live, " new-passphrase ");
        await replacement.Started.Task.WaitAsync(TimeSpan.FromSeconds(4));
        replacement.Emit(Connected("replacement"));
        await Eventually(() => service.ConnectionState == TelemetryConnectionState.Connected);

        rejected.StartCount.Should().Be(1);
        created.Should().Be(2);
    }

    [Fact]
    public async Task DiscoveryChecksBothActionsAndPreservesTheGameRejectionReason()
    {
        GameToggle lights = GameToggles.Known.Single(toggle => toggle.Id == "lights");
        GameToggle mode = GameToggles.Known.Single(toggle => toggle.Id == "mastermode");
        FakeSource source = new();
        source.ClientMock.Setup(client => client.TriggerActionAsync(lights.OnAction, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActionResult(ActionStatus.MapInactive, ""));
        using TelemetryService service = new(new MemoryStore(), SCChannel.Live, _ => source);
        service.IsToggleAvailable("lights").Should().BeNull();

        source.Emit(Connected("flight") with
        {
            Actions = new ValueList<GameAction>(
            [
                new GameAction(lights.OnAction, lights.Category, false),
                new GameAction(lights.OffAction, lights.Category, false),
                new GameAction(mode.OnAction, mode.Category, false)
            ])
        });
        await Eventually(() => service.IsToggleAvailable("lights") == true);

        service.IsToggleAvailable("mastermode").Should().BeFalse();
        ActionResult unsupported = await service.SetToggleAsync("mastermode", true, CancellationToken.None);
        unsupported.Status.Should().Be(ActionStatus.UnknownAction);
        ActionResult result = await service.SetToggleAsync("lights", true, CancellationToken.None);
        result.Status.Should().Be(ActionStatus.MapInactive);
        service.LastActionStatus.Should().Be(ActionStatus.MapInactive);
        source.ClientMock.Verify(client => client.TriggerActionAsync(
            It.IsAny<string>(), It.IsAny<TimeSpan?>(), It.IsAny<CancellationToken>()), Times.Once);
        source.ClientMock.Verify(client => client.GetActionsAsync(It.IsAny<CancellationToken>()), Times.Never);

        source.Emit(Connected("flight") with { Status = TelemetryStreamEventKind.Disconnected, Actions = null });
        await Eventually(() => service.ConnectionState == TelemetryConnectionState.Disconnected);
        service.ActionsAvailable.Should().BeNull();
        service.LastActionStatus.Should().BeNull();
    }

    [Fact]
    public async Task FailedActionRpcDoesNotLeaveAnOlderAcceptedResultDisplayed()
    {
        GameToggle lights = GameToggles.Known.Single(toggle => toggle.Id == "lights");
        FakeSource source = new();
        source.ClientMock.Setup(client => client.TriggerActionAsync(lights.OnAction, null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ActionResult(ActionStatus.Ok, ""));
        source.ClientMock.Setup(client => client.TriggerActionAsync(lights.OffAction, null, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new RpcException(new Status(StatusCode.DeadlineExceeded, "")));
        using TelemetryService service = new(new MemoryStore(), SCChannel.Live, _ => source);
        source.Emit(Connected("flight"));
        await Eventually(() => service.IsToggleAvailable("lights") == true);
        await service.SetToggleAsync("lights", true, CancellationToken.None);

        ActionResult result = await service.SetToggleAsync("lights", false, CancellationToken.None);

        result.Status.Should().Be(ActionStatus.Unknown);
        service.LastActionStatus.Should().Be(ActionStatus.Unknown);
    }

    [Fact]
    public async Task ReconnectionDiscardsInFlightDeduplicationAndLateActionResults()
    {
        GameToggle lights = GameToggles.Known.Single(toggle => toggle.Id == "lights");
        FakeSource source = new();
        TaskCompletionSource<ActionResult> oldResponse = new(TaskCreationOptions.RunContinuationsAsynchronously);
        source.ClientMock.SetupSequence(client => client.TriggerActionAsync(lights.OnAction, null, It.IsAny<CancellationToken>()))
            .Returns(oldResponse.Task)
            .ReturnsAsync(new ActionResult(ActionStatus.Ok, ""));
        using TelemetryService service = new(new MemoryStore(), SCChannel.Live, _ => source);
        source.Emit(Connected("first"));
        await Eventually(() => service.IsToggleAvailable("lights") == true);
        Task<ActionResult> oldRequest = service.SetToggleAsync("lights", true, CancellationToken.None);

        source.Emit(Connected("first") with { Status = TelemetryStreamEventKind.Disconnected, Actions = null });
        await Eventually(() => service.ConnectionState == TelemetryConnectionState.Disconnected);
        source.Emit(Connected("second"));
        await Eventually(() => service.IsToggleAvailable("lights") == true);
        ActionResult current = await service.SetToggleAsync("lights", true, CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(2));
        oldResponse.SetResult(new ActionResult(ActionStatus.MapInactive, ""));
        await oldRequest;

        current.Status.Should().Be(ActionStatus.Ok);
        service.LastActionStatus.Should().Be(ActionStatus.Ok);
        source.ClientMock.Verify(client => client.TriggerActionAsync(
            lights.OnAction, null, It.IsAny<CancellationToken>()), Times.Exactly(2));
    }

    [Fact]
    public async Task SilentStreamsBecomeUnavailableAndRecoverWhenTheSequenceAdvances()
    {
        FakeSource source = new();
        using TelemetryService service = new(new MemoryStore(), SCChannel.Live, _ => source);
        source.Emit(Connected("flight"));
        await Eventually(() => service.ConnectionState == TelemetryConnectionState.Connected);

        await Eventually(() => service.ConnectionState == TelemetryConnectionState.Stale, TimeSpan.FromSeconds(7));

        service.Snapshot.Should().Be(SCStreamDeck.Services.Telemetry.TelemetrySnapshot.Empty);
        service.IsToggleAvailable("lights").Should().BeNull();
        source.Emit(Connected("resumed") with { Header = new TelemetryHeader(2, 0) });
        await Eventually(() => service.ConnectionState == TelemetryConnectionState.Connected);
        service.Snapshot.Game!.GameMode.Should().Be("resumed");
    }

    [Fact]
    public async Task StateWatchersRemainAttachedAcrossChannelChanges()
    {
        FakeSource first = new();
        FakeSource second = new();
        int created = 0;
        using TelemetryService service = new(new MemoryStore(), SCChannel.Live, _ => ++created == 1 ? first : second);
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
        await using IAsyncEnumerator<string?> watcher = service.WatchStateAsync(snapshot => snapshot.Game?.GameMode, timeout.Token)
            .GetAsyncEnumerator(timeout.Token);
        (await watcher.MoveNextAsync()).Should().BeTrue();
        watcher.Current.Should().BeNull();

        first.Emit(Connected("first"));
        (await watcher.MoveNextAsync()).Should().BeTrue();
        watcher.Current.Should().Be("first");

        await service.SetChannelAsync(SCChannel.Ptu);
        (await watcher.MoveNextAsync()).Should().BeTrue();
        watcher.Current.Should().BeNull();

        second.Emit(Connected("second"));
        (await watcher.MoveNextAsync()).Should().BeTrue();
        watcher.Current.Should().Be("second");
    }

    private static SessionSnapshot Connected(string mode) => new(
        TelemetryStreamEventKind.Connected, null, DateTimeOffset.UtcNow,
        null, null, null, null, null, ValueList<GameEventType>.Empty)
    {
        IsFrame = true,
        Header = new TelemetryHeader(1, 0),
        Game = new GameTelemetry(GameState.InGame, false, mode, null),
        Actions = new ValueList<GameAction>(GameToggles.Known.SelectMany(toggle => new[]
        {
            new GameAction(toggle.OnAction, toggle.Category, false),
            new GameAction(toggle.OffAction, toggle.Category, false)
        }).DistinctBy(action => action.Name).ToArray())
    };

    private static async Task Eventually(Func<bool> condition, TimeSpan? wait = null)
    {
        using CancellationTokenSource timeout = new(wait ?? TimeSpan.FromSeconds(4));
        while (!condition()) await Task.Delay(10, timeout.Token);
    }

    private sealed class MemoryStore : ITelemetryPassphraseStore
    {
        private readonly Dictionary<SCChannel, string?> _values = [];
        public string? Load(SCChannel channel) => _values.GetValueOrDefault(channel);
        public void Save(SCChannel channel, string? passphrase) => _values[channel] = passphrase;
    }

    private sealed class FakeSource : ITelemetrySessionSource
    {
        private readonly Channel<SessionSnapshot> _updates = Channel.CreateUnbounded<SessionSnapshot>();
        public Mock<ITelemetryClient> ClientMock { get; } = new();
        public ITelemetryClient Client => ClientMock.Object;
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int StartCount { get; private set; }
        public int ReconnectCount { get; private set; }
        public DynamicTelemetrySchema? Schema { get; private set; }
        public void SetSchema(DynamicTelemetrySchema schema) => Schema = schema;
        public void ReconnectNow() => ReconnectCount++;

        public Task StartAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            StartCount++;
            Started.TrySetResult();
            return Task.CompletedTask;
        }

        public void Emit(SessionSnapshot snapshot) => _updates.Writer.TryWrite(snapshot);
        public void Fail(Exception error) => _updates.Writer.TryComplete(error);
        public ValueTask DisposeAsync()
        {
            _updates.Writer.TryComplete();
            return ValueTask.CompletedTask;
        }

        public async IAsyncEnumerable<TelemetrySourceUpdate> WatchAsync([EnumeratorCancellation] CancellationToken token)
        {
            await foreach (SessionSnapshot snapshot in _updates.Reader.ReadAllAsync(token)) yield return new(snapshot);
        }
    }
}
