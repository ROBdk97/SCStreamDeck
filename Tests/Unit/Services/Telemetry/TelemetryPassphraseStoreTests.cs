using System.Text;
using FluentAssertions;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryPassphraseStoreTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"SCStreamDeck-Passphrase-{Guid.NewGuid():N}");
    private string StorePath => Path.Combine(_directory, "telemetry-passphrase-LIVE.bin");

    [Fact]
    public void SavedPassphraseSurvivesReopeningWithoutPlaintextOnDisk()
    {
        new TelemetryPassphraseStore(_directory).Save(SCChannel.Live, "test-passphrase");

        new TelemetryPassphraseStore(_directory).Load(SCChannel.Live).Should().Be("test-passphrase");
        File.ReadAllBytes(StorePath).AsSpan().IndexOf(Encoding.UTF8.GetBytes("test-passphrase")).Should().Be(-1);
        Directory.GetFiles(_directory).Should().ContainSingle();
    }

    [Fact]
    public void SavingAgainReplacesThePreviousPassphrase()
    {
        TelemetryPassphraseStore store = new(_directory);
        store.Save(SCChannel.Live, "old-passphrase");
        store.Save(SCChannel.Live, "new-passphrase");

        new TelemetryPassphraseStore(_directory).Load(SCChannel.Live).Should().Be("new-passphrase");
        Directory.GetFiles(_directory).Should().ContainSingle();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void ClearingDeletesTheSavedPassphrase(string? passphrase)
    {
        TelemetryPassphraseStore store = new(_directory);
        store.Save(SCChannel.Live, "test-passphrase");

        store.Save(SCChannel.Live, passphrase);

        File.Exists(StorePath).Should().BeFalse();
        new TelemetryPassphraseStore(_directory).Load(SCChannel.Live).Should().BeNull();
    }

    [Fact]
    public void MissingStoreCanBeLoadedAndCleared()
    {
        TelemetryPassphraseStore store = new(_directory);

        store.Load(SCChannel.Live).Should().BeNull();
        store.Save(SCChannel.Live, null);
    }

    [Fact]
    public void CorruptSavedDataDoesNotPreventEnteringANewPassphrase()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllBytes(StorePath, [1, 2, 3]);
        TelemetryPassphraseStore store = new(_directory);

        store.Load(SCChannel.Live).Should().BeNull();
        store.Save(SCChannel.Live, "replacement-passphrase");

        store.Load(SCChannel.Live).Should().Be("replacement-passphrase");
    }

    [Theory]
    [InlineData(SCChannel.Live)]
    [InlineData(SCChannel.Hotfix)]
    [InlineData(SCChannel.Ptu)]
    [InlineData(SCChannel.Eptu)]
    [InlineData(SCChannel.TechPreview)]
    public void ClearingOneChannelPreservesEveryOtherChannelsPassphrase(SCChannel clearedChannel)
    {
        TelemetryPassphraseStore store = new(_directory);
        foreach (SCChannel channel in Enum.GetValues<SCChannel>())
        {
            store.Save(channel, $"passphrase-{channel}");
        }

        store.Save(clearedChannel, null);

        TelemetryPassphraseStore reopened = new(_directory);
        foreach (SCChannel channel in Enum.GetValues<SCChannel>())
        {
            reopened.Load(channel).Should().Be(channel == clearedChannel ? null : $"passphrase-{channel}");
        }
    }

    [Fact]
    public void SharedPassphraseIsMigratedOnlyToTheInitialChannel()
    {
        TelemetryPassphraseStore store = new(_directory);
        store.Save(SCChannel.Live, "old-shared-passphrase");
        string legacyPath = Path.Combine(_directory, "telemetry-passphrase.bin");
        File.Move(StorePath, legacyPath);

        store.MigrateLegacyPassphrase(SCChannel.Ptu);
        store.MigrateLegacyPassphrase(SCChannel.Live);

        store.Load(SCChannel.Ptu).Should().Be("old-shared-passphrase");
        store.Load(SCChannel.Live).Should().BeNull();
        File.Exists(legacyPath).Should().BeFalse();
    }

    [Fact]
    public void MigrationDoesNotOverwriteAnExistingChannelPassphrase()
    {
        TelemetryPassphraseStore store = new(_directory);
        store.Save(SCChannel.Live, "old-shared-passphrase");
        File.Move(StorePath, Path.Combine(_directory, "telemetry-passphrase.bin"));
        store.Save(SCChannel.Live, "channel-passphrase");

        store.MigrateLegacyPassphrase(SCChannel.Live);
        store.MigrateLegacyPassphrase(SCChannel.Ptu);

        store.Load(SCChannel.Live).Should().Be("channel-passphrase");
        store.Load(SCChannel.Ptu).Should().BeNull();
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }
}
