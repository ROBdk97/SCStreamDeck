using FluentAssertions;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Core;

namespace Tests.Unit.Services.Core;

public sealed class RunningGameChannelServiceTests
{
    [Theory]
    [InlineData(SCChannel.Live)]
    [InlineData(SCChannel.Hotfix)]
    [InlineData(SCChannel.Ptu)]
    [InlineData(SCChannel.Eptu)]
    [InlineData(SCChannel.TechPreview)]
    public void MatchesEveryChannelByItsConfiguredExecutablePath(SCChannel channel)
    {
        string folder = Path.Combine(@"C:\Games\Custom", channel.GetFolderName());
        PluginState state = CreateState().WithInstallation(channel,
            new InstallationState(@"C:\Games\Custom", channel, folder, true));

        RunningGameChannelService.FindRunningChannel(
            [Path.Combine(folder, "Bin64", "StarCitizen.exe").ToUpperInvariant()], state)
            .Should().Be(channel);
    }

    [Fact]
    public void DoesNotGuessForUnreadableUnknownOrConflictingProcesses()
    {
        PluginState state = CreateState();

        RunningGameChannelService.FindRunningChannel([null], state).Should().BeNull();
        RunningGameChannelService.FindRunningChannel([@"C:\Other\PTU\Bin64\StarCitizen.exe"], state).Should().BeNull();
        RunningGameChannelService.FindRunningChannel(
            [Executable(SCChannel.Live), Executable(SCChannel.Ptu)], state).Should().BeNull();
        RunningGameChannelService.FindRunningChannel([Executable(SCChannel.Ptu), null], state).Should().BeNull();
        RunningGameChannelService.FindRunningChannel([Executable(SCChannel.Ptu), Executable(SCChannel.Ptu)], state)
            .Should().Be(SCChannel.Ptu);
    }

    [Fact]
    public async Task FollowsGameLaunchAndChannelChangeThenRestoresSavedPreference()
    {
        PluginState state = CreateState();
        SCChannel current = SCChannel.Live;
        IReadOnlyList<string?> paths = [Executable(SCChannel.Ptu)];
        List<SCChannel> switched = [];
        await using RunningGameChannelService service = new(
            () => paths, _ => Task.FromResult<PluginState?>(state), () => true, () => current,
            (channel, _) =>
            {
                current = channel;
                switched.Add(channel);
                return Task.FromResult(true);
            });

        await service.SynchronizeAsync(default);
        await service.SynchronizeAsync(default);
        paths = [Executable(SCChannel.Live)];
        await service.SynchronizeAsync(default);
        paths = [Executable(SCChannel.Ptu)];
        await service.SynchronizeAsync(default);
        paths = [];
        await service.SynchronizeAsync(default);

        switched.Should().Equal(SCChannel.Ptu, SCChannel.Live, SCChannel.Ptu, SCChannel.Live);
        state.SelectedChannel.Should().Be(SCChannel.Live);
    }

    [Fact]
    public async Task DoesNotSwitchForAmbiguousDetectionOrBeforeInitialization()
    {
        bool initialized = false;
        IReadOnlyList<string?> paths = [Executable(SCChannel.Ptu)];
        List<SCChannel> switched = [];
        await using RunningGameChannelService service = new(
            () => paths, _ => Task.FromResult<PluginState?>(CreateState()), () => initialized, () => SCChannel.Live,
            (channel, _) => { switched.Add(channel); return Task.FromResult(true); });

        await service.SynchronizeAsync(default);
        initialized = true;
        paths = [null];
        await service.SynchronizeAsync(default);
        paths = [Executable(SCChannel.Live), Executable(SCChannel.Ptu)];
        await service.SynchronizeAsync(default);

        switched.Should().BeEmpty();
    }

    [Fact]
    public async Task RetriesFailedChannelSwitches()
    {
        int attempts = 0;
        await using RunningGameChannelService service = new(
            () => [Executable(SCChannel.Ptu)], _ => Task.FromResult<PluginState?>(CreateState()),
            () => true, () => SCChannel.Live,
            (_, _) => { attempts++; return Task.FromResult(false); });

        await service.SynchronizeAsync(default);
        await service.SynchronizeAsync(default);

        attempts.Should().Be(2);
    }

    [Fact]
    public async Task MonitorRecoversFromProcessQueryFailureAndStopsOnDisposal()
    {
        int queries = 0;
        TaskCompletionSource<SCChannel> selected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        RunningGameChannelService service = new(
            () => ++queries == 1 ? throw new InvalidOperationException("Process exited") : [Executable(SCChannel.Ptu)],
            _ => Task.FromResult<PluginState?>(CreateState()), () => true, () => SCChannel.Live,
            (channel, _) => { selected.TrySetResult(channel); return Task.FromResult(true); });

        try
        {
            service.Start();
            SCChannel channel = await selected.Task.WaitAsync(TimeSpan.FromSeconds(10));
            channel.Should().Be(SCChannel.Ptu);
        }
        finally
        {
            await service.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    private static string Executable(SCChannel channel) =>
        Path.Combine(@"C:\Games\StarCitizen", channel.GetFolderName(), "Bin64", "StarCitizen.exe");

    private static PluginState CreateState() => new(DateTime.UtcNow, SCChannel.Live, null,
        new InstallationState(@"C:\Games\StarCitizen", SCChannel.Live, @"C:\Games\StarCitizen\LIVE"),
        null, new InstallationState(@"C:\Games\StarCitizen", SCChannel.Ptu, @"C:\Games\StarCitizen\PTU"), null);
}
