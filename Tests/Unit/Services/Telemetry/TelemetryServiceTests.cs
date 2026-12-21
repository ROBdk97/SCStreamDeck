using System.Net;
using System.Net.Sockets;
using FluentAssertions;
using Google.Protobuf;
using Google.Protobuf.Reflection;
using ROBdk97.ScLocalTelemetry.Client;
using ROBdk97.ScLocalTelemetry.Fields;
using ROBdk97.ScLocalTelemetry.Streaming;
using SCStreamDeck.Common;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Core;
using SCStreamDeck.Services.Installation;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryServiceTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"SCStreamDeck-Telemetry-{Guid.NewGuid():N}");
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Uri _address;
    private readonly List<string?> _sessionPassphrases = [];

    public TelemetryServiceTests()
    {
        _listener.Start();
        _address = new Uri($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}");
    }

    [Fact]
    public async Task SavedPassphraseIsUsedWhenTheServiceRestarts()
    {
        using (TelemetryService service = new(CreateStore(), SCChannel.Live, CreateSession))
        {
            await service.SetPassphraseAsync(SCChannel.Live, "saved-passphrase");
            service.PassphraseConfigured.Should().BeTrue();
        }

        using TelemetryService restarted = new(CreateStore(), SCChannel.Live, CreateSession);

        restarted.PassphraseConfigured.Should().BeTrue();
        _sessionPassphrases[^1].Should().Be("saved-passphrase");
    }

    [Fact]
    public async Task ProfileReaderUsesTheConfiguredChannelPathIncludingCustomInstallations()
    {
        string live = Path.Combine(_directory, "custom", "LIVE");
        string ptu = Path.Combine(_directory, "custom", "PTU");
        string profile = Path.Combine(ptu, "USER", "Client", "123", "Profiles", "default");
        Directory.CreateDirectory(profile);
        await File.WriteAllTextAsync(Path.Combine(profile, "attributes.xml"),
            "<Attributes><Attr name=\"GameTelemetryPassphrase\" value=\"ptu-profile\" /></Attributes>");
        StateService state = new(new TestPathProvider(_directory), new SystemFileSystem());
        await state.SaveStateAsync(PluginState.CreateDefault()
            .WithInstallation(SCChannel.Live, new InstallationState(_directory, SCChannel.Live, live, true))
            .WithInstallation(SCChannel.Ptu, new InstallationState(_directory, SCChannel.Ptu, ptu, true)));
        TelemetryProfileCredentialSource source = new(state);

        (await source.ReadAsync(SCChannel.Live)).Should().BeNull();
        (await source.ReadAsync(SCChannel.Ptu)).Should().Be("ptu-profile");
        (await source.ReadAsync(SCChannel.Eptu)).Should().BeNull();
    }

    [Fact]
    public async Task SchemaSourceUsesOnlyTheConfiguredChannelAndFallsBackForMissingInstallations()
    {
        string live = Path.Combine(_directory, "custom", "LIVE");
        string ptu = Path.Combine(_directory, "custom", "PTU");
        foreach ((string path, string field) in new[] { (live, "live_field"), (ptu, "ptu_field") })
        {
            string bin = Path.Combine(path, "Bin64");
            Directory.CreateDirectory(bin);
            FileDescriptorProto descriptor = new()
            {
                Name = "sc/game/telemetry/v1/test.proto",
                Package = "sc.game.telemetry.v1",
                Syntax = "proto3",
                MessageType =
                {
                    new DescriptorProto
                    {
                        Name = "TelemetryStreamResponse",
                        Field = { new FieldDescriptorProto { Name = field, Number = 500,
                            Label = FieldDescriptorProto.Types.Label.Optional, Type = FieldDescriptorProto.Types.Type.String } }
                    }
                }
            };
            await File.WriteAllBytesAsync(Path.Combine(bin, "StarCitizen.exe"), descriptor.ToByteArray());
        }
        StateService state = new(new TestPathProvider(_directory), new SystemFileSystem());
        await state.SaveStateAsync(PluginState.CreateDefault()
            .WithInstallation(SCChannel.Live, new InstallationState(_directory, SCChannel.Live, live, true))
            .WithInstallation(SCChannel.Ptu, new InstallationState(_directory, SCChannel.Ptu, ptu, true)));
        TelemetrySchemaSource source = new(state);

        TelemetryFieldCatalog liveCatalog = new(await source.LoadAsync(SCChannel.Live, CancellationToken.None));
        TelemetryFieldCatalog ptuCatalog = new(await source.LoadAsync(SCChannel.Ptu, CancellationToken.None));
        liveCatalog.Find("live_field").Should().NotBeNull();
        liveCatalog.Find("ptu_field").Should().BeNull();
        ptuCatalog.Find("ptu_field").Should().NotBeNull();
        ptuCatalog.Find("live_field").Should().BeNull();
        TelemetryFieldCatalog fallback = new(await source.LoadAsync(SCChannel.Eptu, CancellationToken.None));
        fallback.Find("actor.vitals.heart_rate").Should().NotBeNull();
        await File.WriteAllBytesAsync(Path.Combine(ptu, "Bin64", "StarCitizen.exe"), [1, 2, 3]);
        var invalid = await source.LoadAsync(SCChannel.Ptu, CancellationToken.None);
        invalid.IsFallback.Should().BeTrue();
        new TelemetryFieldCatalog(invalid).Find("actor.vitals.heart_rate").Should().NotBeNull();

        using CancellationTokenSource canceled = new();
        await canceled.CancelAsync();
        Func<Task> load = async () => await source.LoadAsync(SCChannel.Live, canceled.Token);
        await load.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ClearedPassphraseStaysClearedAfterRestart()
    {
        CreateStore().Save(SCChannel.Live, "saved-passphrase");
        using (TelemetryService service = new(CreateStore(), SCChannel.Live, CreateSession))
        {
            await service.SetPassphraseAsync(SCChannel.Live, null);
            service.PassphraseConfigured.Should().BeFalse();
        }

        using TelemetryService restarted = new(CreateStore(), SCChannel.Live, CreateSession);

        restarted.PassphraseConfigured.Should().BeFalse();
        _sessionPassphrases[^1].Should().BeNull();
    }

    [Fact]
    public async Task FailedSaveLeavesTheCurrentSessionUnchanged()
    {
        using TelemetryService service = new(new FailingPassphraseStore(), SCChannel.Live, CreateSession);
        ITelemetryClient originalClient = service.Client;

        Func<Task> save = () => service.SetPassphraseAsync(SCChannel.Live, "new-passphrase");
        await save.Should().ThrowAsync<IOException>();

        service.Client.Should().BeSameAs(originalClient);
        service.PassphraseConfigured.Should().BeTrue();
        _sessionPassphrases.Should().Equal("saved-passphrase");
    }

    [Fact]
    public async Task OverlappingUpdatesKeepTheSavedAndActivePassphrasesInSync()
    {
        TelemetryPassphraseStore store = CreateStore();
        using TelemetryService service = new(store, SCChannel.Live, CreateSession);

        await Task.WhenAll(Enumerable.Range(0, 12).Select(index =>
            Task.Run(() => service.SetPassphraseAsync(SCChannel.Live, index % 3 == 0 ? null : $"passphrase-{index}"))));

        store.Load(SCChannel.Live).Should().Be(_sessionPassphrases[^1]);
        service.PassphraseConfigured.Should().Be(_sessionPassphrases[^1] != null);
    }

    [Fact]
    public async Task SwitchingChannelsLoadsOnlyThatChannelsPassphrase()
    {
        TelemetryPassphraseStore store = CreateStore();
        store.Save(SCChannel.Live, "live-passphrase");
        store.Save(SCChannel.Ptu, "ptu-passphrase");
        using TelemetryService service = new(store, SCChannel.Ptu, CreateSession);
        _sessionPassphrases[^1].Should().Be("ptu-passphrase");

        await service.SetChannelAsync(SCChannel.Live);
        _sessionPassphrases[^1].Should().Be("live-passphrase");
        service.Channel.Should().Be(SCChannel.Live);

        await service.SetChannelAsync(SCChannel.Eptu);
        _sessionPassphrases[^1].Should().BeNull();
        service.PassphraseConfigured.Should().BeFalse();

        await service.SetChannelAsync(SCChannel.Ptu);
        _sessionPassphrases[^1].Should().Be("ptu-passphrase");
    }

    [Fact]
    public async Task SavingForAnInactiveChannelDoesNotChangeTheActiveSession()
    {
        using TelemetryService service = new(CreateStore(), SCChannel.Ptu, CreateSession);
        ITelemetryClient originalClient = service.Client;

        await service.SetPassphraseAsync(SCChannel.Live, "live-passphrase");

        service.Client.Should().BeSameAs(originalClient);
        service.Channel.Should().Be(SCChannel.Ptu);
        service.PassphraseConfigured.Should().BeFalse();

        await service.SetChannelAsync(SCChannel.Live);
        _sessionPassphrases[^1].Should().Be("live-passphrase");
    }

    [Fact]
    public async Task CancellingTheSourceWatcherStopsTheUnderlyingReconnectLoop()
    {
        TelemetrySession session = new(new StarCitizenTelemetryOptions { Address = _address });
        await using TelemetrySessionSource source = new(session);
        using CancellationTokenSource cancellation = new();
        await source.StartAsync(CancellationToken.None);
        await using IAsyncEnumerator<TelemetrySourceUpdate> watcher =
            source.WatchAsync(cancellation.Token).GetAsyncEnumerator();
        (await watcher.MoveNextAsync()).Should().BeTrue();

        cancellation.Cancel();
        Func<Task> read = async () =>
        {
            while (await watcher.MoveNextAsync()) { }
        };
        await read.Should().ThrowAsync<OperationCanceledException>();

        session.Current.Should().BeEquivalentTo(new
        {
            Status = TelemetryStreamEventKind.Disconnected,
            Reason = "Stopped"
        });
    }

    [Fact]
    public async Task TelemetryStreamLoadsItsRuntimeDependenciesBeforeRetryingAnUnavailableEndpoint()
    {
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        await using TelemetrySession session = new(new StarCitizenTelemetryOptions
        {
            Address = new Uri($"http://127.0.0.1:{port}"),
            Passphrase = "test-passphrase"
        });
        using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(10));
        await session.StartAsync(timeout.Token);

        await foreach (TelemetrySessionUpdate update in session.WatchAsync(timeout.Token))
        {
            if (update.Snapshot.Status == TelemetryStreamEventKind.Disconnected &&
                update.Snapshot.Reason != null)
            {
                update.Snapshot.Reason.Should().StartWith("Unavailable");
                return;
            }
        }

        Assert.Fail("The telemetry stream stopped instead of reconnecting.");
    }

    private TelemetryPassphraseStore CreateStore() => new(_directory);

    private sealed class TestPathProvider(string directory) : PathProviderService(directory, directory);

    private TelemetrySession CreateSession(string? passphrase)
    {
        _sessionPassphrases.Add(passphrase);
        return new TelemetrySession(new StarCitizenTelemetryOptions { Address = _address, Passphrase = passphrase });
    }

    private sealed class FailingPassphraseStore : ITelemetryPassphraseStore
    {
        public string Load(SCChannel channel) => "saved-passphrase";
        public void Save(SCChannel channel, string? passphrase) => throw new IOException("Test save failure.");
    }

    public void Dispose()
    {
        _listener.Stop();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
