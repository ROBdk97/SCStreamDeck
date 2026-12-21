using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using SCStreamDeck.Common;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Core;
using SCStreamDeck.Services.Installation;

namespace Tests.Unit.Services.Core;

public sealed class StateServiceTests
{
    [Fact]
    public async Task ThemeChangesNotifyDisplaysAfterTheNewSelectionIsSaved()
    {
        using TestStateFile testState = new();
        StateService state = new(new TestPathProvider(testState.CacheDirectory), new SystemFileSystem());
        int changes = 0;
        state.ThemeChanged += () => changes++;

        await state.UpdateSelectedThemeAsync("crimson-corsair.css");
        changes.Should().Be(1);
        (await state.GetSelectedThemeAsync()).Should().Be("crimson-corsair.css");
        await state.DeleteStateFileAsync();
        changes.Should().Be(2);
    }

    [Fact]
    public async Task InitialLoadCannotOverwriteAGlobalPreferenceSavedWhileItWasLoading()
    {
        using TestStateFile testState = new();
        TaskCompletionSource<string> reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Mock<IFileSystem> files = new(MockBehavior.Strict);
        files.Setup(file => file.FileExists(It.IsAny<string>())).Returns(true);
        files.Setup(file => file.ReadAllTextAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(reading.Task);
        files.Setup(file => file.WriteAllTextAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        StateService state = new(new TestPathProvider(testState.CacheDirectory), files.Object);

        Task<PluginState?> initialLoad = state.LoadStateAsync();
        Task save = state.SaveStateAsync(PluginState.CreateDefault() with { PreferTelemetry = false });
        reading.SetResult(JsonConvert.SerializeObject(PluginState.CreateDefault()));
        await save;

        (await initialLoad)!.PreferTelemetry.Should().BeTrue();
        (await state.GetPreferTelemetryAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task TelemetryPreferencePersistsGloballyWithoutChangingOtherSettings()
    {
        using TestStateFile testState = new();
        TestPathProvider paths = new(testState.CacheDirectory);
        StateService state = new(paths, new SystemFileSystem());
        int changes = 0;
        state.TelemetryPreferenceChanged += () => changes++;

        (await state.GetPreferTelemetryAsync()).Should().BeTrue();
        await state.UpdatePreferTelemetryAsync(false);
        await state.UpdateSelectedChannelAsync(SCChannel.Ptu);
        await state.UpdatePreferTelemetryAsync(true);
        await state.UpdateSelectedThemeAsync("crimson-corsair.css");

        StateService reloaded = new(paths, new SystemFileSystem());
        (await reloaded.GetPreferTelemetryAsync()).Should().BeTrue();
        (await reloaded.LoadStateAsync())!.SelectedChannel.Should().Be(SCChannel.Ptu);
        (await reloaded.GetSelectedThemeAsync()).Should().Be("crimson-corsair.css");
        changes.Should().Be(2);

        await state.UpdatePreferTelemetryAsync(false);
        changes.Should().Be(3);
        StateService disabled = new(paths, new SystemFileSystem());
        (await disabled.GetPreferTelemetryAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task OverlappingStateMutationsPreserveAllUpdatedFields()
    {
        using TestStateFile testState = new();
        TaskCompletionSource firstSaveStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseFirstSave = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int saveCount = 0;
        string? persistedState = null;
        Mock<IFileSystem> files = new(MockBehavior.Strict);
        files.Setup(file => file.FileExists(It.IsAny<string>())).Returns(false);
        files.Setup(file => file.WriteAllTextAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Returns((string _, string contents, CancellationToken _) =>
            {
                persistedState = contents;
                if (Interlocked.Increment(ref saveCount) == 1)
                {
                    firstSaveStarted.SetResult();
                    return releaseFirstSave.Task;
                }

                return Task.CompletedTask;
            });
        StateService state = new(new TestPathProvider(testState.CacheDirectory), files.Object);
        InstallationState installation = new(
            testState.CacheDirectory,
            SCChannel.Ptu,
            Path.Combine(testState.CacheDirectory, "PTU"));

        Task themeUpdate = state.UpdateSelectedThemeAsync("crimson-corsair.css");
        await firstSaveStarted.Task;
        Task channelUpdate = state.UpdateSelectedChannelAsync(SCChannel.Ptu);
        Task preferenceUpdate = state.UpdatePreferTelemetryAsync(false);
        Task installationUpdate = state.UpdateInstallationAsync(SCChannel.Ptu, installation);

        releaseFirstSave.SetResult();
        await Task.WhenAll(themeUpdate, channelUpdate, preferenceUpdate, installationUpdate);

        PluginState? saved = JsonConvert.DeserializeObject<PluginState>(persistedState!);
        saved.Should().NotBeNull();
        saved!.SelectedTheme.Should().Be("crimson-corsair.css");
        saved.SelectedChannel.Should().Be(SCChannel.Ptu);
        saved.PreferTelemetry.Should().BeFalse();
        saved.PtuInstallation.Should().BeEquivalentTo(installation);
        saveCount.Should().Be(4);
    }

    [Fact]
    public async Task ResetCannotBeOverwrittenByAnInFlightMutationOrDropAFollowingMutation()
    {
        using TestStateFile testState = new();
        TaskCompletionSource firstSaveStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseFirstSave = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int saveCount = 0;
        int deleteCount = 0;
        string? persistedState = null;
        Mock<IFileSystem> files = new(MockBehavior.Strict);
        files.Setup(file => file.FileExists(It.IsAny<string>())).Returns(true);
        files.Setup(file => file.ReadAllTextAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(JsonConvert.SerializeObject(PluginState.CreateDefault() with
            {
                PreferTelemetry = false,
                SelectedChannel = SCChannel.Eptu,
                SelectedTheme = "old.css"
            }));
        files.Setup(file => file.DeleteFile(It.IsAny<string>()))
            .Callback(() =>
            {
                Interlocked.Increment(ref deleteCount);
                persistedState = null;
            });
        files.Setup(file => file.WriteAllTextAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Returns((string _, string contents, CancellationToken _) =>
            {
                persistedState = contents;
                if (Interlocked.Increment(ref saveCount) == 1)
                {
                    firstSaveStarted.SetResult();
                    return releaseFirstSave.Task;
                }

                return Task.CompletedTask;
            });
        StateService state = new(new TestPathProvider(testState.CacheDirectory), files.Object);

        Task channelUpdate = state.UpdateSelectedChannelAsync(SCChannel.Ptu);
        await firstSaveStarted.Task;
        Task reset = state.DeleteStateFileAsync();
        Task preferenceUpdate = state.UpdatePreferTelemetryAsync(false);

        releaseFirstSave.SetResult();
        await Task.WhenAll(channelUpdate, reset, preferenceUpdate);

        deleteCount.Should().Be(1);
        saveCount.Should().Be(2);
        PluginState? saved = JsonConvert.DeserializeObject<PluginState>(persistedState!);
        saved.Should().NotBeNull();
        saved!.SelectedChannel.Should().Be(SCChannel.Live);
        saved.SelectedTheme.Should().BeNull();
        saved.PreferTelemetry.Should().BeFalse();
    }

    [Fact]
    public async Task TelemetryPreferenceEventCanTriggerAnotherStateMutation()
    {
        using TestStateFile testState = new();
        StateService state = new(new TestPathProvider(testState.CacheDirectory), new SystemFileSystem());
        Task? reentrantUpdate = null;
        state.TelemetryPreferenceChanged += () =>
        {
            if (reentrantUpdate == null)
            {
                reentrantUpdate = state.UpdateSelectedThemeAsync("from-event.css");
            }
        };

        await state.UpdatePreferTelemetryAsync(false);
        await reentrantUpdate!;

        PluginState? saved = await state.LoadStateAsync();
        saved.Should().NotBeNull();
        saved!.PreferTelemetry.Should().BeFalse();
        saved.SelectedTheme.Should().Be("from-event.css");
    }

    [Fact]
    public async Task OverlappingTelemetryPreferenceUpdatesPersistInCallOrder()
    {
        using TestStateFile testState = new();
        TaskCompletionSource firstSaveStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource releaseFirstSave = new(TaskCreationOptions.RunContinuationsAsynchronously);
        string? persistedState = null;
        int saveCount = 0;
        Mock<IFileSystem> files = new(MockBehavior.Strict);
        files.Setup(file => file.FileExists(It.IsAny<string>())).Returns(false);
        files.Setup(file => file.WriteAllTextAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Returns((string _, string contents, CancellationToken _) =>
            {
                persistedState = contents;
                if (Interlocked.Increment(ref saveCount) == 1)
                {
                    firstSaveStarted.SetResult();
                    return releaseFirstSave.Task;
                }

                return Task.CompletedTask;
            });
        StateService state = new(new TestPathProvider(testState.CacheDirectory), files.Object);

        Task firstUpdate = state.UpdatePreferTelemetryAsync(false);
        await firstSaveStarted.Task;
        Task secondUpdate = state.UpdatePreferTelemetryAsync(true);

        saveCount.Should().Be(1);
        releaseFirstSave.SetResult();
        await Task.WhenAll(firstUpdate, secondUpdate);

        saveCount.Should().Be(2);
        PluginState? saved = JsonConvert.DeserializeObject<PluginState>(persistedState!);
        saved.Should().NotBeNull();
        saved!.PreferTelemetry.Should().BeTrue();
        (await state.GetPreferTelemetryAsync()).Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TelemetryPreferenceUpdateGateRecoversAfterFailedOrCancelledSave(bool cancelSave)
    {
        using TestStateFile testState = new();
        TaskCompletionSource firstSaveStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int saveCount = 0;
        string? persistedState = null;
        Mock<IFileSystem> files = new(MockBehavior.Strict);
        files.Setup(file => file.FileExists(It.IsAny<string>())).Returns(false);
        files.Setup(file => file.WriteAllTextAsync(
                It.IsAny<string>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()))
            .Returns((string _, string contents, CancellationToken cancellationToken) =>
            {
                if (Interlocked.Increment(ref saveCount) == 1)
                {
                    firstSaveStarted.SetResult();
                    return cancelSave
                        ? Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken)
                        : Task.FromException(new IOException("save failed"));
                }

                persistedState = contents;
                return Task.CompletedTask;
            });
        StateService state = new(new TestPathProvider(testState.CacheDirectory), files.Object);
        using CancellationTokenSource cancellation = new();

        Task firstUpdate = state.UpdatePreferTelemetryAsync(false, cancellation.Token);
        await firstSaveStarted.Task;
        if (cancelSave)
        {
            await cancellation.CancelAsync();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => firstUpdate);
        }
        else
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => firstUpdate);
        }

        await state.UpdatePreferTelemetryAsync(false);

        saveCount.Should().Be(2);
        PluginState? saved = JsonConvert.DeserializeObject<PluginState>(persistedState!);
        saved.Should().NotBeNull();
        saved!.PreferTelemetry.Should().BeFalse();
        (await state.GetPreferTelemetryAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task ResetRestoresDefaultTelemetryPreferenceAndNotifiesExistingKeys()
    {
        using TestStateFile testState = new();
        StateService state = new(new TestPathProvider(testState.CacheDirectory), new SystemFileSystem());
        await state.UpdatePreferTelemetryAsync(false);
        int changes = 0;
        state.TelemetryPreferenceChanged += () => changes++;

        await state.DeleteStateFileAsync();

        changes.Should().Be(1);
        (await state.GetPreferTelemetryAsync()).Should().BeTrue();
    }

    [Fact]
    public async Task LoadStateAsync_NoStateFile_ReturnsNull()
    {
        using TestStateFile testState = new();
        TestPathProvider pathProvider = new(testState.CacheDirectory);
        StateService stateService = new(pathProvider, new SystemFileSystem());

        PluginState? result = await stateService.LoadStateAsync();

        result.Should().BeNull();
    }

    [Fact]
    public async Task LoadStateAsync_ValidStateFile_ReturnsPluginState()
    {
        using TestStateFile testState = new();
        PluginState expectedState = CreateValidState();
        testState.WriteState(expectedState);

        TestPathProvider pathProvider = new(testState.CacheDirectory);
        StateService stateService = new(pathProvider, new SystemFileSystem());

        PluginState? result = await stateService.LoadStateAsync();

        result.Should().NotBeNull();
        result.SelectedChannel.Should().Be(expectedState.SelectedChannel);
        result.LiveInstallation.Should().NotBeNull();
        result.LiveInstallation!.RootPath.Should().Be(expectedState.LiveInstallation!.RootPath);
    }

    [Fact]
    public async Task LoadStateAsync_InvalidJson_ReturnsNull()
    {
        using TestStateFile testState = new();
        testState.WriteInvalidJson();

        TestPathProvider pathProvider = new(testState.CacheDirectory);
        StateService stateService = new(pathProvider, new SystemFileSystem());

        PluginState? result = await stateService.LoadStateAsync();

        result.Should().BeNull();
    }

    [Fact]
    public async Task LoadStateAsync_CancellationToken_CancelsOperation()
    {
        using TestStateFile testState = new();
        PluginState validState = CreateValidState();
        testState.WriteState(validState);

        CancellationTokenSource cts = new();
        await cts.CancelAsync();


        TestPathProvider pathProvider = new(testState.CacheDirectory);
        StateService stateService = new(pathProvider, new SystemFileSystem());

        await Assert.ThrowsAsync<TaskCanceledException>(() => stateService.LoadStateAsync(cts.Token));
        cts.Dispose();
    }

    [Fact]
    public async Task SaveAndLoad_Cycle_PreservesState()
    {
        using TestStateFile testState = new();
        PluginState originalState = CreateValidState();

        TestPathProvider pathProvider = new(testState.CacheDirectory);
        StateService stateService = new(pathProvider, new SystemFileSystem());

        await stateService.SaveStateAsync(originalState);
        PluginState? loadedState = await stateService.LoadStateAsync();

        loadedState.Should().NotBeNull();
        loadedState.SelectedChannel.Should().Be(originalState.SelectedChannel);
        loadedState.LiveInstallation!.RootPath.Should().Be(originalState.LiveInstallation!.RootPath);
    }

    [Fact]
    public async Task LoadStateAsync_MissingOptionalFields_ReturnsValidState()
    {
        using TestStateFile testState = new();
        PluginState minimalState = new(
            DateTime.UtcNow,
            SCChannel.Live,
            null,
            null,
            null,
            null,
            null
        );
        testState.WriteState(minimalState);

        TestPathProvider pathProvider = new(testState.CacheDirectory);
        StateService stateService = new(pathProvider, new SystemFileSystem());

        PluginState? result = await stateService.LoadStateAsync();

        result.Should().NotBeNull();
        result.LiveInstallation.Should().BeNull();
        result.HotfixInstallation.Should().BeNull();
        result.PtuInstallation.Should().BeNull();
        result.EptuInstallation.Should().BeNull();
    }

    [Fact]
    public async Task GetCachedCandidatesAsync_ReturnsNull_WhenStateNotValid()
    {
        using TestStateFile testState = new();

        TestPathProvider pathProvider = new(testState.CacheDirectory);
        StateService stateService = new(pathProvider, new SystemFileSystem());

        IReadOnlyList<SCInstallCandidate>? result = await stateService.GetCachedCandidatesAsync();

        result.Should().BeNull();
    }

    [Fact]
    public async Task GetCachedCandidatesAsync_ReturnsCandidates_WhenStateValid()
    {
        using TestStateFile testState = new();
        string livePath = Path.Combine(testState.CacheDirectory, "LIVE");
        Directory.CreateDirectory(livePath);
        await File.WriteAllTextAsync(Path.Combine(livePath, "Data.p4k"), "test");

        InstallationState liveInstall = new(
            testState.CacheDirectory,
            SCChannel.Live,
            livePath
        );

        PluginState validState = new(
            DateTime.UtcNow,
            SCChannel.Live,
            null,
            liveInstall,
            null,
            null,
            null
        );
        testState.WriteState(validState);

        TestPathProvider pathProvider = new(testState.CacheDirectory);
        StateService stateService = new(pathProvider, new SystemFileSystem());

        IReadOnlyList<SCInstallCandidate>? result = await stateService.GetCachedCandidatesAsync();

        result.Should().NotBeNull();
        result.Should().HaveCountGreaterThanOrEqualTo(1);
    }


    [Fact]
    public async Task DeleteStateFile_DeletesStateFile_WhenPresent()
    {
        using TestStateFile testState = new();
        PluginState state = CreateValidState();
        testState.WriteState(state);

        TestPathProvider pathProvider = new(testState.CacheDirectory);
        StateService stateService = new(pathProvider, new SystemFileSystem());

        await stateService.DeleteStateFileAsync();

        string stateFile = Path.Combine(testState.CacheDirectory, ".plugin-state.json");
        File.Exists(stateFile).Should().BeFalse();

        PluginState? loaded = await stateService.LoadStateAsync();
        loaded.Should().BeNull();
    }

    [Fact]
    public void Constructor_ThrowsArgumentNullException_WhenPathProviderIsNull()
    {
        Action act = () => new StateService(null!, new SystemFileSystem());

        act.Should().Throw<ArgumentNullException>().WithParameterName("pathProvider");
    }

    [Fact]
    public async Task LoadStateAsync_ValidatesStatePath_UsingPathProvider()
    {
        using TestStateFile testState = new();
        TrackingPathProvider pathProvider = new(testState.CacheDirectory);

        Mock<IFileSystem> fileSystem = new(MockBehavior.Strict);
        fileSystem.Setup(fs => fs.FileExists(It.IsAny<string>())).Returns(false);

        StateService stateService = new(pathProvider, fileSystem.Object);

        PluginState? result = await stateService.LoadStateAsync();

        result.Should().BeNull();
        pathProvider.GetSecureCachePathCallCount.Should().Be(1);
        pathProvider.LastRelativePath.Should().Be(".plugin-state.json");
    }

    [Fact]
    public async Task DeleteStateFile_ValidatesStatePath_UsingPathProvider()
    {
        using TestStateFile testState = new();
        TrackingPathProvider pathProvider = new(testState.CacheDirectory);

        Mock<IFileSystem> fileSystem = new(MockBehavior.Strict);
        fileSystem.Setup(fs => fs.FileExists(It.IsAny<string>())).Returns(false);

        StateService stateService = new(pathProvider, fileSystem.Object);

        await stateService.DeleteStateFileAsync();

        pathProvider.GetSecureCachePathCallCount.Should().Be(1);
        pathProvider.LastRelativePath.Should().Be(".plugin-state.json");
        fileSystem.Verify(fs => fs.DeleteFile(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task SaveStateAsync_ThrowsArgumentNullException_WhenStateIsNull()
    {
        using TestStateFile testState = new();
        TestPathProvider pathProvider = new(testState.CacheDirectory);
        StateService stateService = new(pathProvider, new SystemFileSystem());

        Func<Task> act = async () => await stateService.SaveStateAsync(null!);

        await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("state");
    }

    private static PluginState CreateValidState()
    {
        InstallationState liveInstall = new(
            "C:/Games/StarCitizen",
            SCChannel.Live,
            "C:/Games/StarCitizen/LIVE"
        );

        return new PluginState(
            DateTime.UtcNow,
            SCChannel.Live,
            null,
            liveInstall,
            null,
            null,
            null
        );
    }

    private sealed class TestPathProvider(string cacheDir) : PathProviderService(cacheDir, cacheDir)
    {
        public override string GetSecureCachePath(string relativePath) =>
            SecurePathValidator.GetSecurePath(relativePath, CacheDirectory);
    }

    private sealed class TrackingPathProvider(string cacheDir) : PathProviderService(cacheDir, cacheDir)
    {
        public int GetSecureCachePathCallCount { get; private set; }
        public string? LastRelativePath { get; private set; }

        public override string GetSecureCachePath(string relativePath)
        {
            GetSecureCachePathCallCount++;
            LastRelativePath = relativePath;
            return base.GetSecureCachePath(relativePath);
        }
    }

    private sealed class TestStateFile : IDisposable
    {
        public TestStateFile()
        {
            CacheDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            StateFilePath = Path.Combine(CacheDirectory, ".plugin-state.json");
            Directory.CreateDirectory(CacheDirectory);
        }

        public string CacheDirectory { get; }

        private string StateFilePath { get; }

        public void Dispose()
        {
            if (Directory.Exists(CacheDirectory))
            {
                Directory.Delete(CacheDirectory, true);
            }
        }

        public void WriteState(PluginState state) =>
            File.WriteAllText(StateFilePath, JsonConvert.SerializeObject(state, Formatting.Indented));

        public void WriteInvalidJson() => File.WriteAllText(StateFilePath, "{ invalid json }");
    }
}
