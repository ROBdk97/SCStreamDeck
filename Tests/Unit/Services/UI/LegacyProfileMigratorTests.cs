using System.Text;
using FluentAssertions;
using ICSharpCode.SharpZipLib.Zip;
using Newtonsoft.Json.Linq;
using SCStreamDeck.ActionKeys;
using SCStreamDeck.Models;
using SCStreamDeck.Services.UI;

namespace Tests.Unit.Services.UI;

public sealed class LegacyProfileMigratorTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "SCStreamDeck-MigrationTests", Guid.NewGuid().ToString("N"));
    private static readonly IReadOnlyDictionary<string, string> s_emptyCatalog = new Dictionary<string, string>();
    private string Profiles => Path.Combine(_root, "ProfilesV3");
    private string Backups => Path.Combine(_root, "backups");

    [Theory]
    [InlineData("--update-profile-actions", true)]
    [InlineData("--migrate-telemetry-stats", true)]
    [InlineData("--migrate-legacy-profiles", false)]
    public void MigrationArguments_RouteSupportedFlags(string flag, bool expectedUpdateControls)
    {
        string[] args = [flag, "en", "ready", "ptu"];

        SCStreamDeck.Program.TryParseMigrationArguments(args, out SCChannel channel, out bool updateControls)
            .Should().BeTrue();
        channel.Should().Be(SCChannel.Ptu);
        updateControls.Should().Be(expectedUpdateControls);
    }

    [Fact]
    public void MigrationArguments_RejectUnknownFlagsAndInvalidArguments()
    {
        SCStreamDeck.Program.TryParseMigrationArguments(
            ["--other", "en", "ready", "ptu"], out _, out _).Should().BeFalse();
        SCStreamDeck.Program.TryParseMigrationArguments(
            ["--update-profile-actions", "en", "ready"], out _, out _).Should().BeFalse();
        SCStreamDeck.Program.TryParseMigrationArguments(
            ["--migrate-telemetry-stats", "en", "ready", "999"], out _, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData(true, SCChannel.Ptu, SCChannel.Live, SCChannel.Ptu)]
    [InlineData(false, SCChannel.Ptu, SCChannel.Live, SCChannel.Live)]
    public void MigrationChannel_UsesActiveChannelWhenInitialized(
        bool initialized, SCChannel current, SCChannel preferred, SCChannel expected)
    {
        ControlPanelKey.SelectMigrationChannel(initialized, current, preferred).Should().Be(expected);
    }

    [Fact]
    public void WaitForStreamDeckExit_RetriesUntilStoppedOrCancelled()
    {
        int prompts = 0;
        int checks = 0;
        bool result = LegacyMigrationHelper.WaitForStreamDeckExit(
            () => { prompts++; return true; },
            () => ++checks == 1);
        result.Should().BeTrue();
        prompts.Should().Be(2);
        checks.Should().Be(2);

        checks = 0;
        result = LegacyMigrationHelper.WaitForStreamDeckExit(() => false, () => { checks++; return false; });
        result.Should().BeFalse();
        checks.Should().Be(0);
    }

    [Fact]
    public void MigrateTelemetryStats_PreservesImagesSettingsAndBackup()
    {
        const string original = """
            {"Actions":[{"Name":"Telemetry Stat","UUID":"com.robdk97.scstreamdeck.telemetrystat","Plugin":{"UUID":"com.robdk97.scstreamdeck"},"Settings":{"selection":"field:vehicle.speed","showLabel":false,"fieldDisplay":{"field":"field:vehicle.speed","precision":2}},"States":[{"Image":"custom/icon.png","Title":"custom","FontSize":11}]},{"UUID":"com.other.plugin"}]}
            """;
        string manifest = WriteManifest("stat.sdProfile", original);
        File.WriteAllText(Path.Combine(Profiles, "stat.sdProfile", "icon.png"), "original image");

        LegacyProfileMigrator.Scan(Profiles, s_emptyCatalog).Profiles.Should().Be(0);
        LegacyProfileMigrator.Scan(Profiles, s_emptyCatalog, updateControls: true)
            .Should().Be(new LegacyProfileMigrator.ScanResult(1, 1, 0));
        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(
            Profiles, Backups, () => false, s_emptyCatalog, updateControls: true);

        JObject converted = JObject.Parse(File.ReadAllText(manifest));
        JToken action = converted["Actions"]![0]!;
        action["UUID"]!.Value<string>().Should().Be("com.robdk97.scstreamdeck.adaptivekey");
        action["Settings"]!["telemetryDisplayEnabled"]!.Value<bool>().Should().BeTrue();
        action["Settings"]!["instrumentStyle"]!.Value<bool>().Should().BeTrue();
        action["Settings"]!["fieldDisplay"]!["precision"]!.Value<int>().Should().Be(2);
        action["States"]![0]!["Image"]!.Value<string>().Should().Be("custom/icon.png");
        action["States"]![0]!["Title"]!.Value<string>().Should().Be("custom");
        File.ReadAllText(Path.Combine(result.BackupPath!, "stat.sdProfile", "manifest.json")).Should().Be(original);
        File.ReadAllText(Path.Combine(result.BackupPath!, "stat.sdProfile", "icon.png")).Should().Be("original image");
        LegacyProfileMigrator.Scan(Profiles, s_emptyCatalog, updateControls: true).Profiles.Should().Be(0);
        string logPath = Path.Combine(_root, "migration.log");
        LegacyMigrationLog.WriteResult(logPath, result, updateControls: true);
        File.ReadAllText(logPath).Should().Contain("mode=profile-action-update")
            .And.Contain("profileActionsUpdated=1").And.NotContain("mhwlngActionsConverted");
    }

    [Fact]
    public void MigrateTelemetryAction_PreservesSelectionLabelAndCustomImage()
    {
        const string original = """
            {"Actions":[{"Name":"Telemetry Action","UUID":"com.robdk97.scstreamdeck.telemetryaction",
              "Settings":{"selection":"player_emote_wave","showLabel":false},
              "States":[{"Image":"custom/wave.png","Title":"Wave"}]},
              {"UUID":"com.robdk97.scstreamdeck.telemetryaction","Settings":{"selection":"  "}}]}
            """;
        string manifest = WriteManifest("actions.sdProfile", original);

        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(
            Profiles, Backups, () => false, s_emptyCatalog, updateControls: true);

        result.Converted.Should().Be(1);
        result.Skipped.Should().Be(1);
        JToken actions = JObject.Parse(File.ReadAllText(manifest))["Actions"]!;
        actions[0]!["UUID"]!.Value<string>().Should().Be("com.robdk97.scstreamdeck.adaptivekey");
        actions[0]!["Settings"]!["directTelemetryAction"]!.Value<string>().Should().Be("player_emote_wave");
        actions[0]!["Settings"]!["directTelemetryShowLabel"]!.Value<bool>().Should().BeFalse();
        actions[0]!["States"]![0]!["Image"]!.Value<string>().Should().Be("custom/wave.png");
        actions[0]!["States"]![0]!["Title"]!.Value<string>().Should().Be("Wave");
        actions[1]!["UUID"]!.Value<string>().Should().Be("com.robdk97.scstreamdeck.telemetryaction");
        File.ReadAllText(Path.Combine(result.BackupPath!, "actions.sdProfile", "manifest.json")).Should().Be(original);
    }

    [Fact]
    public void UpdateControls_ConvertsSafeTelemetryTogglesAndPreservesBothStateImages()
    {
        const string original = """
            {"Actions":[{"Name":"Telemetry Toggle","UUID":"com.robdk97.scstreamdeck.telemetrytoggle",
              "Settings":{"selection":"lights","showLabel":false,"showValue":true,"instrumentStyle":false},
              "States":[{"Image":"off.png","Title":"Off"},{"Image":"on.png","Title":"On"}]},
              {"UUID":"com.robdk97.scstreamdeck.telemetrytoggle","Settings":{"selection":"lights","future":true}},
              {"UUID":"com.robdk97.scstreamdeck.telemetrytoggle","Settings":{"selection":"lights","showLabel":"bad"}},
              {"UUID":"com.robdk97.scstreamdeck.telemetrytoggle","Plugin":{"UUID":"other"},"Settings":{"selection":"lights"}}]}
            """;
        string manifest = WriteManifest("toggle.sdProfile", original);

        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(
            Profiles, Backups, () => false, s_emptyCatalog, updateControls: true);

        result.Converted.Should().Be(1);
        result.Skipped.Should().Be(3);
        JArray actions = (JArray)JObject.Parse(File.ReadAllText(manifest))["Actions"]!;
        actions[0]!["UUID"]!.Value<string>().Should().Be("com.robdk97.scstreamdeck.togglekey");
        actions[0]!["Settings"]!["telemetrySelection"]!.Value<string>().Should().Be("lights");
        actions[0]!["Settings"]!["directTelemetryToggle"]!.Value<bool>().Should().BeTrue();
        actions[0]!["Settings"]!["showLabel"]!.Value<bool>().Should().BeFalse();
        actions[0]!["Settings"]!["instrumentStyle"]!.Value<bool>().Should().BeFalse();
        actions[0]!["States"]![0]!["Image"]!.Value<string>().Should().Be("off.png");
        actions[0]!["States"]![1]!["Image"]!.Value<string>().Should().Be("on.png");
        actions[1]!["UUID"]!.Value<string>().Should().Be("com.robdk97.scstreamdeck.telemetrytoggle");
        File.ReadAllText(Path.Combine(result.BackupPath!, "toggle.sdProfile", "manifest.json")).Should().Be(original);
        LegacyProfileMigrator.Scan(Profiles, s_emptyCatalog, updateControls: true).Profiles.Should().Be(0);
    }

    [Fact]
    public void UpdateControls_PreservesTelemetryToggleDefaultInstrumentAppearance()
    {
        const string original = """
            {"UUID":"com.robdk97.scstreamdeck.telemetrytoggle","Settings":{"selection":"lights"}}
            """;
        string manifest = WriteManifest("default-toggle.sdProfile", original);

        LegacyProfileMigrator.Migrate(Profiles, Backups, () => false, s_emptyCatalog, updateControls: true);

        JObject converted = JObject.Parse(File.ReadAllText(manifest));
        converted["Settings"]!["instrumentStyle"]!.Value<bool>().Should().BeTrue();
    }

    [Fact]
    public void UpdateControls_ConvertsSafeTelemetryDialAndKeepsPagesSettingsAndImages()
    {
        const string original = """
            {"Actions":[{"Name":"Telemetry Dial","UUID":"com.robdk97.scstreamdeck.telemetrydial",
              "Settings":{"selection":"field:speed","pages":["field:speed","field:health"],"allowActions":true,
                "fieldDisplay":{"field":"field:speed","precision":1}},
              "States":[{"Image":"custom/dial.png","Title":"Speed"}]},
              {"UUID":"com.robdk97.scstreamdeck.telemetrydial","Settings":{"pages":[],"future":true}},
              {"UUID":"com.robdk97.scstreamdeck.telemetrydial","Settings":{"pages":"invalid"}},
              {"UUID":"com.robdk97.scstreamdeck.telemetrydial","Plugin":{"UUID":"other"},"Settings":{}}]}
            """;
        string manifest = WriteManifest("dial.sdProfile", original);

        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(
            Profiles, Backups, () => false, s_emptyCatalog, updateControls: true);

        result.Converted.Should().Be(1);
        result.Skipped.Should().Be(3);
        JArray actions = (JArray)JObject.Parse(File.ReadAllText(manifest))["Actions"]!;
        actions[0]!["UUID"]!.Value<string>().Should().Be("com.robdk97.scstreamdeck.adaptivedial");
        actions[0]!["Settings"]!["telemetryDialMode"]!.Value<bool>().Should().BeTrue();
        actions[0]!["Settings"]!["allowActions"]!.Value<bool>().Should().BeTrue();
        JToken.DeepEquals(actions[0]!["Settings"]!["pages"],
            JObject.Parse(original)["Actions"]![0]!["Settings"]!["pages"]).Should().BeTrue();
        actions[0]!["Settings"]!["fieldDisplay"]!["precision"]!.Value<int>().Should().Be(1);
        actions[0]!["States"]![0]!["Image"]!.Value<string>().Should().Be("custom/dial.png");
        actions[1]!["UUID"]!.Value<string>().Should().Be("com.robdk97.scstreamdeck.telemetrydial");
        File.ReadAllText(Path.Combine(result.BackupPath!, "dial.sdProfile", "manifest.json")).Should().Be(original);
        LegacyProfileMigrator.Scan(Profiles, s_emptyCatalog, updateControls: true).Profiles.Should().Be(0);
    }

    [Fact]
    public void MigrateTelemetryStats_LeavesUnknownSettingsAndOwnersUnchanged()
    {
        const string original = """
            {"Actions":[{"UUID":"com.robdk97.scstreamdeck.telemetrystat","Settings":{"futureSetting":true}},
              {"UUID":"com.robdk97.scstreamdeck.telemetrystat","Settings":{"instrumentStyle":"invalid"}},
              {"UUID":"com.robdk97.scstreamdeck.telemetrystat","Plugin":{"UUID":"com.other"},"Settings":{}}]}
            """;
        string manifest = WriteManifest("stat.sdProfile", original);

        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(
            Profiles, Backups, () => false, s_emptyCatalog, updateControls: true);

        result.Profiles.Should().Be(0);
        result.Skipped.Should().Be(3);
        result.ProfileSummaries.SelectMany(profile => profile.SkippedActions.Keys)
            .Should().Contain(item => item.ActionType == "telemetry-stat");
        File.ReadAllText(manifest).Should().Be(original);
        Directory.Exists(Backups).Should().BeFalse();
    }

    [Fact]
    public void UpdateControls_LeavesUnsupportedToggleAndDialActionsUnchanged()
    {
        const string original = """
            {"Actions":[{"UUID":"com.robdk97.scstreamdeck.togglekey","Settings":{"function":"toggle"}},
              {"UUID":"com.robdk97.scstreamdeck.telemetrydial","Settings":{"selection":"field:vehicle.speed","future":true}}]}
            """;
        string manifest = WriteManifest("unsupported.sdProfile", original);

        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(
            Profiles, Backups, () => false, s_emptyCatalog, updateControls: true);

        result.Profiles.Should().Be(0);
        result.Converted.Should().Be(0);
        result.Skipped.Should().Be(1);
        File.ReadAllText(manifest).Should().Be(original);
        Directory.Exists(Backups).Should().BeFalse();
    }

    [Fact]
    public void UpdateControls_ConvertsRegisteredActionsWithoutMigratingOtherActions()
    {
        const string original = """
            {"Actions":[{"UUID":"com.robdk97.scstreamdeck.telemetrystat","Settings":{}},
              {"UUID":"com.robdk97.scstreamdeck.telemetryaction","Settings":{"selection":"wave"}},
              {"UUID":"com.robdk97.scstreamdeck.telemetryaction","Settings":{"selection":""}},
              {"UUID":"com.robdk97.scstreamdeck.telemetryfuture","Settings":{}},
              {"UUID":"com.jarex985.scstreamdeck.adaptivekey"}]}
            """;
        string manifest = WriteManifest("mixed.sdProfile", original);

        LegacyProfileMigrator.Scan(Profiles, s_emptyCatalog, updateControls: true)
            .Should().Be(new LegacyProfileMigrator.ScanResult(1, 2, 1));
        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(
            Profiles, Backups, () => false, s_emptyCatalog, updateControls: true);

        result.Converted.Should().Be(2);
        result.Skipped.Should().Be(1);
        result.JarexReferences.Should().Be(0);
        JArray actions = (JArray)JObject.Parse(File.ReadAllText(manifest))["Actions"]!;
        actions[0]!["UUID"]!.Value<string>().Should().Be("com.robdk97.scstreamdeck.adaptivekey");
        actions[1]!["UUID"]!.Value<string>().Should().Be("com.robdk97.scstreamdeck.adaptivekey");
        for (int i = 2; i < actions.Count; i++)
        {
            JToken.DeepEquals(actions[i], JObject.Parse(original)["Actions"]![i]).Should().BeTrue();
        }
        File.ReadAllText(Path.Combine(result.BackupPath!, "mixed.sdProfile", "manifest.json")).Should().Be(original);
    }

    [Fact]
    public void Migrate_BacksUpAndConvertsOnlyLegacyIdentifiers()
    {
        string profile = Path.Combine(Profiles, "one.sdProfile");
        string manifest = Path.Combine(profile, "Profiles", "page", "manifest.json");
        Directory.CreateDirectory(Path.GetDirectoryName(manifest)!);
        const string original = "{\"Actions\":[{\"UUID\":\"com.jarex985.scstreamdeck.adaptivekey\",\"Plugin\":{\"UUID\":\"com.jarex985.scstreamdeck\"},\"Settings\":{\"text\":\"com.jarex985.scstreamdeck\"}},{\"UUID\":\"com.other.plugin\"}]}";
        File.WriteAllText(manifest, original, new UTF8Encoding(true));
        File.WriteAllText(Path.Combine(profile, "icon.txt"), "image");
        string untouched = WriteManifest("two.sdProfile", "{\"UUID\":\"com.other.plugin\"}");

        LegacyProfileMigrator.Scan(Profiles, s_emptyCatalog).Profiles.Should().Be(1);
        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(Profiles, Backups, () => false, s_emptyCatalog);

        result.Profiles.Should().Be(1);
        result.JarexReferences.Should().Be(2);
        string expected = original.Replace("\"UUID\":\"com.jarex985.scstreamdeck",
            "\"UUID\":\"com.robdk97.scstreamdeck", StringComparison.Ordinal);
        File.ReadAllText(manifest).Should().Be(expected);
        File.ReadAllBytes(manifest).AsSpan().StartsWith(Encoding.UTF8.Preamble).Should().BeTrue();
        File.ReadAllText(Path.Combine(result.BackupPath!, "one.sdProfile", "Profiles", "page", "manifest.json"))
            .Should().Be(original);
        File.ReadAllText(Path.Combine(result.BackupPath!, "one.sdProfile", "icon.txt")).Should().Be("image");
        File.ReadAllText(untouched).Should().Be("{\"UUID\":\"com.other.plugin\"}");
        LegacyProfileMigrator.Scan(Profiles, s_emptyCatalog).Profiles.Should().Be(0);
    }

    [Fact]
    public void Migrate_WhenStreamDeckIsRunning_DoesNotChangeOrBackUpProfiles()
    {
        string manifest = WriteManifest("one.sdProfile", "{\"UUID\":\"com.jarex985.scstreamdeck.togglekey\"}");

        Action migrate = () => LegacyProfileMigrator.Migrate(Profiles, Backups, () => true, s_emptyCatalog);

        migrate.Should().Throw<InvalidOperationException>();
        File.ReadAllText(manifest).Should().Contain("com.jarex985.scstreamdeck");
        Directory.Exists(Backups).Should().BeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Migrate_WhenStreamDeckStartsDuringConversion_RollsBackIfItStopsAgain(bool updateControls)
    {
        string original = updateControls
            ? "{\"UUID\":\"com.robdk97.scstreamdeck.telemetrystat\",\"Settings\":{}}"
            : "{\"UUID\":\"com.jarex985.scstreamdeck.adaptivekey\"}";
        string first = WriteManifest("one.sdProfile", original);
        string second = WriteManifest("two.sdProfile", original);
        int checks = 0;
        LegacyProfileMigrator.MigrationProgress progress = new();

        Action migrate = () => LegacyProfileMigrator.Migrate(
            Profiles, Backups, () => ++checks == 3, s_emptyCatalog, progress, updateControls: updateControls);

        migrate.Should().Throw<IOException>().WithMessage("*Backup:*");
        File.ReadAllText(first).Should().Be(original);
        File.ReadAllText(second).Should().Be(original);
        Directory.GetDirectories(Backups).Should().ContainSingle();
        progress.Stage.Should().Be(LegacyProfileMigrator.MigrationStage.RolledBack);
    }

    [Fact]
    public void Migrate_WhenStreamDeckKeepsRunning_ReportsRollbackWasSkipped()
    {
        WriteManifest("one.sdProfile", "{\"UUID\":\"com.jarex985.scstreamdeck.adaptivekey\"}");
        WriteManifest("two.sdProfile", "{\"UUID\":\"com.jarex985.scstreamdeck.togglekey\"}");
        int checks = 0;
        LegacyProfileMigrator.MigrationProgress progress = new();

        Action migrate = () => LegacyProfileMigrator.Migrate(Profiles, Backups, () => ++checks >= 3, s_emptyCatalog, progress);

        migrate.Should().Throw<IOException>().WithMessage("*partially converted*");
        progress.Stage.Should().Be(LegacyProfileMigrator.MigrationStage.RollbackSkippedStreamDeckRunning);
    }

    [Fact]
    public void Migrate_WhenConvertedManifestChangesBeforeRollback_DoesNotOverwriteNewContents()
    {
        string first = WriteManifest("one.sdProfile", "{\"UUID\":\"com.jarex985.scstreamdeck.adaptivekey\"}");
        string second = WriteManifest("two.sdProfile", "{\"UUID\":\"com.jarex985.scstreamdeck.togglekey\"}");
        string? modified = null;
        int checks = 0;
        LegacyProfileMigrator.MigrationProgress progress = new();

        bool IsRunning()
        {
            if (++checks != 3)
            {
                return false;
            }
            modified = new[] { first, second }.Single(path => File.ReadAllText(path).Contains("com.robdk97", StringComparison.Ordinal));
            File.WriteAllText(modified, "{\"external\":\"change\"}");
            return true;
        }

        Action migrate = () => LegacyProfileMigrator.Migrate(Profiles, Backups, IsRunning, s_emptyCatalog, progress);

        migrate.Should().Throw<IOException>().WithMessage("*rollback was incomplete*Backup:*");
        modified.Should().NotBeNull();
        File.ReadAllText(modified!).Should().Be("{\"external\":\"change\"}");
        progress.Stage.Should().Be(LegacyProfileMigrator.MigrationStage.RollbackFailed);
    }

    [Fact]
    public void Migrate_InvalidMatchingManifest_DoesNotModifyAnyProfiles()
    {
        string good = WriteManifest("one.sdProfile", "{\"UUID\":\"com.jarex985.scstreamdeck\"}");
        _ = WriteManifest("two.sdProfile", "{\"UUID\":\"com.jarex985.scstreamdeck\"");

        Action migrate = () => LegacyProfileMigrator.Migrate(Profiles, Backups, () => false, s_emptyCatalog);

        migrate.Should().Throw<Newtonsoft.Json.JsonException>();
        File.ReadAllText(good).Should().Contain("com.jarex985.scstreamdeck");
        Directory.Exists(Backups).Should().BeFalse();
    }

    [Fact]
    public void Migrate_MhwlngStaticActions_ConvertsOnlyMatchedActionsAndPreservesOtherBytes()
    {
        const string original = """
            {"Actions":[{"Name":"Static Button","UUID":"com.mhwlng.starcitizen.static","Plugin":{"Name":"Star Citizen","UUID":"com.mhwlng.starcitizen"},"Settings":{"function":"player_emotes-emote_blah","clickSound":"C:\\sound.wav"},"States":[{"Image":"image.png","FontSize":11}]},{"UUID":"com.mhwlng.starcitizen.static","Settings":{"function":"player-unknown","clickSound":""}},{"UUID":"com.mhwlng.starcitizen.static","Settings":{"function":""}},{"UUID":"com.mhwlng.starcitizen.macro","Settings":{"function":"player_emotes-emote_blah"}}]}
            """;
        string manifest = WriteManifest("one.sdProfile", original);
        Dictionary<string, string> catalog = new(StringComparer.OrdinalIgnoreCase)
        {
            ["player_emotes-emote_blah"] = "v2|emote_blah|player_emotes"
        };

        LegacyProfileMigrator.ScanResult scan = LegacyProfileMigrator.Scan(Profiles, catalog);
        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(Profiles, Backups, () => false, catalog);

        scan.Should().Be(new LegacyProfileMigrator.ScanResult(1, 1, 3));
        result.Converted.Should().Be(1);
        result.Skipped.Should().Be(3);
        string expected = original.Replace("\"Name\":\"Static Button\",\"UUID\":\"com.mhwlng.starcitizen.static\",\"Plugin\":{\"Name\":\"Star Citizen\",\"UUID\":\"com.mhwlng.starcitizen\"}",
                "\"Name\":\"Adaptive Key\",\"UUID\":\"com.robdk97.scstreamdeck.adaptivekey\",\"Plugin\":{\"Name\":\"Star Citizen Stream Deck\",\"UUID\":\"com.robdk97.scstreamdeck\"}", StringComparison.Ordinal)
            .Replace("\"function\":\"player_emotes-emote_blah\",\"clickSound\":\"C:\\\\sound.wav\"",
                "\"function\":\"v2|emote_blah|player_emotes\",\"clickSound\":\"C:\\\\sound.wav\",\"clickSoundPath\":\"C:\\\\sound.wav\"", StringComparison.Ordinal);
        File.ReadAllText(manifest).Should().Be(expected);
        File.ReadAllText(Path.Combine(result.BackupPath!, "one.sdProfile", "manifest.json")).Should().Be(original);
        LegacyProfileMigrator.Scan(Profiles, catalog).Should().Be(new LegacyProfileMigrator.ScanResult(0, 0, 3));
    }

    [Fact]
    public void Migrate_MhwlngDial_MapsBindingsAndPreservesBackup()
    {
        const string original = """
            {"Name":"Dial Button","UUID":"com.mhwlng.starcitizen.dial","Plugin":{"Name":"Star Citizen","UUID":"com.mhwlng.starcitizen"},"Settings":{"functioncw":"player-right","functionccw":"player-left","functionpress":"player-push","functiontouchpress":"player-touch","functiontouchlongpress":"","delay":"40"},"States":[{"Image":"dial.png","Title":"Dial"}]}
            """;
        string manifest = WriteManifest("dial.sdProfile", original);
        Dictionary<string, string> catalog = new()
        {
            ["player-left"] = "v2|left|player",
            ["player-right"] = "v2|right|player",
            ["player-push"] = "v2|push|player",
            ["player-touch"] = "v2|touch|player"
        };
        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(Profiles, Backups, () => false, catalog);
        result.Converted.Should().Be(1);
        JObject converted = JObject.Parse(File.ReadAllText(manifest));
        converted["UUID"]!.Value<string>().Should().Be("com.robdk97.scstreamdeck.adaptivedial");
        converted["Plugin"]!["UUID"]!.Value<string>().Should().Be("com.robdk97.scstreamdeck");
        converted["Settings"]!["rotateLeftFunction"]!.Value<string>().Should().Be("v2|left|player");
        converted["Settings"]!["rotateRightFunction"]!.Value<string>().Should().Be("v2|right|player");
        converted["Settings"]!["pressFunction"]!.Value<string>().Should().Be("v2|push|player");
        converted["Settings"]!["touchFunctionsEnabled"]!.Value<bool>().Should().BeTrue();
        foreach (string zone in new[] { "touchLeftFunction", "touchMiddleFunction", "touchRightFunction" })
            converted["Settings"]![zone]!.Value<string>().Should().Be("v2|touch|player");
        converted["States"]![0]!["Image"]!.Value<string>().Should().Be("dial.png");
        File.ReadAllText(Path.Combine(result.BackupPath!, "dial.sdProfile", "manifest.json")).Should().Be(original);
        LegacyProfileMigrator.Scan(Profiles, catalog).Profiles.Should().Be(0);
    }

    [Fact]
    public void Migrate_MixedJarexAndMhwlngDial_ConvertsBothAndKeepsBackup()
    {
        const string original = """
            {"Actions":[{"UUID":"com.jarex985.scstreamdeck.adaptivekey","Plugin":{"UUID":"com.jarex985.scstreamdeck"}},{"UUID":"com.mhwlng.starcitizen.dial","Settings":{"functiontouchpress":"player-touch"}}]}
            """;
        string manifest = WriteManifest("mixed.sdProfile", original);
        Dictionary<string, string> catalog = new() { ["player-touch"] = "v2|touch|player" };
        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(Profiles, Backups, () => false, catalog);
        JObject converted = JObject.Parse(File.ReadAllText(manifest));
        result.JarexReferences.Should().Be(2);
        result.Converted.Should().Be(1);
        converted["Actions"]![0]!["UUID"]!.Value<string>().Should().Be("com.robdk97.scstreamdeck.adaptivekey");
        converted["Actions"]![1]!["UUID"]!.Value<string>().Should().Be("com.robdk97.scstreamdeck.adaptivedial");
        File.ReadAllText(Path.Combine(result.BackupPath!, "mixed.sdProfile", "manifest.json")).Should().Be(original);
        LegacyProfileMigrator.Scan(Profiles, catalog).Profiles.Should().Be(0);
    }

    [Theory]
    [InlineData("{\"functiontouchlongpress\":\"player-touch\"}")]
    [InlineData("{\"functioncw\":\"player-right\",\"functiontouchpress\":\"player-touch\",\"delay\":\"100\"}")]
    [InlineData("{\"functioncw\":\"player-right\"}")]
    [InlineData("{\"functiontouchpress\":\"player-unknown\"}")]
    [InlineData("{\"functiontouchpress\":\"player-touch\",\"future\":true}")]
    public void Migrate_MhwlngDial_LeavesUnsupportedOrUnresolvedBindingsUnchanged(string settings)
    {
        string original = $"{{\"UUID\":\"com.mhwlng.starcitizen.dial\",\"Settings\":{settings}}}";
        string manifest = WriteManifest("dial.sdProfile", original);
        Dictionary<string, string> catalog = new()
        {
            ["player-right"] = "v2|right|player",
            ["player-touch"] = "v2|touch|player"
        };
        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(Profiles, Backups, () => false, catalog);
        result.Converted.Should().Be(0);
        result.Skipped.Should().Be(1);
        File.ReadAllText(manifest).Should().Be(original);
    }

    [Fact]
    public void LoadCatalog_RejectsAmbiguousLegacyIds()
    {
        string cache = Path.Combine(_root, "cache");
        Directory.CreateDirectory(cache);
        File.WriteAllText(Path.Combine(cache, "LIVE-keybindings.json"),
            "{\"actions\":[{\"mapName\":\"foo-bar\",\"name\":\"baz\"},{\"mapName\":\"foo\",\"name\":\"bar-baz\"},{\"mapName\":\"player\",\"name\":\"jump\"}]}");

        IReadOnlyDictionary<string, string> catalog = LegacyActionCatalog.Load(cache, SCChannel.Live);

        catalog.Should().NotContainKey("foo-bar-baz");
        catalog.Should().Contain("player-jump", "v2|jump|player");
    }

    [Theory]
    [InlineData("spaceship_movement-v_ifcs_toggle_gravity_compensation", "spaceship_movement", "v_ifcs_gravity_compensation_toggle")]
    [InlineData("spaceship_movement-v_toggle_vtol", "spaceship_movement", "v_vtol_toggle")]
    public void Migrate_RenamedAction_DoesNotUseFilteredCatalogAsCompleteTargetList(string oldId, string map, string action)
    {
        string cache = Path.Combine(_root, "cache");
        Directory.CreateDirectory(cache);
        File.WriteAllText(Path.Combine(cache, "LIVE-keybindings.json"),
            $"{{\"actions\":[{{\"mapName\":\"{map}\",\"name\":\"{action}\"}}]}}");
        string path = WriteManifest("one.sdProfile",
            $"{{\"UUID\":\"com.mhwlng.starcitizen.static\",\"Settings\":{{\"function\":\"{oldId}\"}}}}");
        IReadOnlyDictionary<string, string> catalog = LegacyActionCatalog.Load(cache, SCChannel.Live);

        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(Profiles, Backups, () => false, catalog);

        result.Converted.Should().Be(0);
        result.Skipped.Should().Be(1);
        File.ReadAllText(path).Should().Contain($"\"function\":\"{oldId}\"");
    }

    [Fact]
    public void LoadCatalog_RenamesOnlyWhenTargetExistsAndOriginalIsAbsent()
    {
        string cache = Path.Combine(_root, "cache");
        Directory.CreateDirectory(cache);
        string path = Path.Combine(cache, "LIVE-keybindings.json");
        File.WriteAllText(path, "{\"actions\":[{\"mapName\":\"player\",\"name\":\"jump\"}]}");
        LegacyActionCatalog.Load(cache, SCChannel.Live).Should().NotContainKey("player-selectgadget");
        LegacyActionCatalog.Load(cache, SCChannel.Live).Should().NotContainKey("spaceship_weapons-v_weapon_gimbal_mode_cycle_all");

        File.WriteAllText(path,
            "{\"actions\":[{\"mapName\":\"player\",\"name\":\"selectgadget\"},{\"mapName\":\"player\",\"name\":\"select_gadget_pit\"}]}");
        LegacyActionCatalog.Load(cache, SCChannel.Live).Should().Contain("player-selectgadget", "v2|selectgadget|player");
    }

    [Fact]
    public void LoadCatalog_DoesNotMixLiveAndPtuActions()
    {
        string cache = Path.Combine(_root, "cache");
        Directory.CreateDirectory(cache);
        File.WriteAllText(Path.Combine(cache, "LIVE-keybindings.json"),
            "{\"actions\":[{\"mapName\":\"spaceship_general\",\"name\":\"v_open_all_doors\"}]}");
        File.WriteAllText(Path.Combine(cache, "PTU-keybindings.json"),
            "{\"actions\":[{\"mapName\":\"seat_general\",\"name\":\"v_open_all_doors\"}]}");

        LegacyActionCatalog.Load(cache, SCChannel.Live).Should()
            .Contain("spaceship_general-v_open_all_doors", "v2|v_open_all_doors|spaceship_general")
            .And.NotContainKey("seat_general-v_open_all_doors");
        LegacyActionCatalog.Load(cache, SCChannel.Ptu).Should()
            .Contain("seat_general-v_open_all_doors", "v2|v_open_all_doors|seat_general")
            .And.NotContainKey("spaceship_general-v_open_all_doors");
    }

    [Fact]
    public void LoadVerified_RejectsMissingStaleOrDifferentInstallation()
    {
        string cache = Path.Combine(_root, "cache");
        string channel = Path.Combine(_root, "LIVE");
        Directory.CreateDirectory(cache);
        Directory.CreateDirectory(channel);
        string p4k = Path.Combine(channel, "Data.p4k");
        File.WriteAllText(p4k, "fixture");
        FileInfo info = new(p4k);
        JObject catalog = new()
        {
            ["metadata"] = new JObject
            {
                ["dataP4kPath"] = p4k,
                ["dataP4kSize"] = info.Length,
                ["dataP4kLastWrite"] = info.LastWriteTime
            },
            ["actions"] = new JArray(new JObject { ["mapName"] = "player", ["name"] = "jump" })
        };
        File.WriteAllText(Path.Combine(cache, "LIVE-keybindings.json"), catalog.ToString());
        LegacyActionCatalog.LoadVerified(cache, SCChannel.Live).Should().BeEmpty();

        string statePath = Path.Combine(cache, ".plugin-state.json");
        JObject state = new() { ["liveInstallation"] = new JObject { ["channelPath"] = channel } };
        File.WriteAllText(statePath, state.ToString());
        LegacyActionCatalog.LoadVerified(cache, SCChannel.Live).Should().ContainKey("player-jump");

        File.AppendAllText(p4k, "changed");
        LegacyActionCatalog.LoadVerified(cache, SCChannel.Live).Should().BeEmpty();
        state["liveInstallation"]!["channelPath"] = Path.Combine(_root, "other");
        File.WriteAllText(statePath, state.ToString());
        LegacyActionCatalog.LoadVerified(cache, SCChannel.Live).Should().BeEmpty();
    }

    [Theory]
    [InlineData("spaceship_weapons-v_weapon_ads_toggle", "spaceship_view-v_ads_toggle", "spaceship_view", "v_ads_toggle")]
    [InlineData("spaceship_weapons-v_weapon_manual_gimbal_cycle_source", "spaceship_weapons-v_weapon_gimbals_unlocked_cycle_source", "spaceship_weapons", "v_weapon_gimbals_unlocked_cycle_source")]
    public void ConfirmedAlias_RequiresAvailableUnambiguousTargetAndDoesNotReplaceOldAction(
        string oldId, string newId, string targetMap, string targetAction)
    {
        Dictionary<string, string> aliases = new(StringComparer.OrdinalIgnoreCase) { [oldId] = newId };
        Dictionary<string, string> target = new(StringComparer.OrdinalIgnoreCase) { [newId] = $"v2|{targetAction}|{targetMap}" };
        string targetXml = $"<root><actionmap name=\"{targetMap}\"><action name=\"{targetAction}\" /></actionmap></root>";
        IReadOnlyDictionary<string, string> mapped = LegacyActionCatalog.AddConfirmedAliases(target, targetXml, aliases);
        mapped.Should().Contain(oldId, target[newId]);

        byte[] source = Encoding.UTF8.GetBytes($"{{\"UUID\":\"com.mhwlng.starcitizen.static\",\"Settings\":{{\"function\":\"{oldId}\"}}}}");
        LegacyManifestConverter.Conversion converted = LegacyManifestConverter.Convert(source, mapped);
        converted.Converted.Should().Be(1);
        Encoding.UTF8.GetString(converted.Bytes).Should().Contain(target[newId]);
        LegacyManifestConverter.Conversion unavailable = LegacyManifestConverter.Convert(source,
            LegacyActionCatalog.AddConfirmedAliases(s_emptyCatalog, targetXml, aliases));
        unavailable.SkipReasons[LegacyManifestConverter.SkipReason.UnavailableFunction].Should().Be(1);
        LegacyManifestConverter.Conversion missing = LegacyManifestConverter.Convert(
            Encoding.UTF8.GetBytes("{\"UUID\":\"com.mhwlng.starcitizen.static\",\"Settings\":{\"function\":\"\"}}"), mapped);
        missing.SkipReasons[LegacyManifestConverter.SkipReason.MissingFunction].Should().Be(1);

        LegacyActionCatalog.AddConfirmedAliases(s_emptyCatalog, targetXml, aliases).Should().NotContainKey(oldId);
        LegacyActionCatalog.AddConfirmedAliases(target, "<root />", aliases).Should().NotContainKey(oldId);
        string duplicateTarget = $"<root><actionmap name=\"{targetMap}\"><action name=\"{targetAction}\" /><action name=\"{targetAction}\" /></actionmap></root>";
        LegacyActionCatalog.AddConfirmedAliases(target, duplicateTarget, aliases).Should().NotContainKey(oldId);

        int split = oldId.IndexOf('-', StringComparison.Ordinal);
        string oldMap = oldId[..split];
        string oldAction = oldId[(split + 1)..];
        string both = $"<root><actionmap name=\"{oldMap}\"><action name=\"{oldAction}\" /></actionmap><actionmap name=\"{targetMap}\"><action name=\"{targetAction}\" /></actionmap></root>";
        LegacyActionCatalog.AddConfirmedAliases(target, both, aliases).Should().NotContainKey(oldId);
        target[oldId] = $"v2|{oldAction}|{oldMap}";
        LegacyActionCatalog.AddConfirmedAliases(target, both, aliases).Should().Contain(oldId, target[oldId]);
    }

    [Fact]
    public async Task PreviouslySkippedActions_RetryWithVerifiedAdsAlias_ButNotUnverifiedGimbal()
    {
        const string ads = "spaceship_weapons-v_weapon_ads_toggle";
        const string gimbal = "spaceship_weapons-v_weapon_manual_gimbal_cycle_source";
        const string targetXml = "<root><actionmap name=\"spaceship_view\"><action name=\"v_ads_toggle\" /></actionmap><actionmap name=\"spaceship_weapons\"><action name=\"v_weapon_gimbals_unlocked_cycle_source\" /></actionmap></root>";
        string cache = Path.Combine(_root, "cache");
        string channel = Path.Combine(_root, "LIVE");
        Directory.CreateDirectory(cache);
        Directory.CreateDirectory(channel);
        string p4k = Path.Combine(channel, "Data.p4k");
        using (FileStream stream = File.Create(p4k))
        using (ZipOutputStream archive = new(stream))
        {
            archive.PutNextEntry(new ZipEntry("Data/Libs/Config/defaultProfile.xml"));
            byte[] xml = Encoding.UTF8.GetBytes(targetXml);
            archive.Write(xml, 0, xml.Length);
            archive.CloseEntry();
        }
        FileInfo info = new(p4k);
        JObject data = new()
        {
            ["metadata"] = new JObject { ["dataP4kPath"] = p4k, ["dataP4kSize"] = info.Length, ["dataP4kLastWrite"] = info.LastWriteTime },
            ["actions"] = new JArray(
                new JObject { ["mapName"] = "spaceship_view", ["name"] = "v_ads_toggle" },
                new JObject { ["mapName"] = "spaceship_weapons", ["name"] = "v_weapon_gimbals_unlocked_cycle_source" })
        };
        File.WriteAllText(Path.Combine(cache, "LIVE-keybindings.json"), data.ToString());
        File.WriteAllText(Path.Combine(cache, ".plugin-state.json"),
            new JObject { ["liveInstallation"] = new JObject { ["channelPath"] = channel } }.ToString());
        string original = $"{{\"Actions\":[{{\"UUID\":\"com.mhwlng.starcitizen.static\",\"Settings\":{{\"function\":\"{ads}\"}}}},{{\"UUID\":\"com.mhwlng.starcitizen.static\",\"Settings\":{{\"function\":\"{gimbal}\"}}}},{{\"UUID\":\"com.mhwlng.starcitizen.static\",\"Settings\":{{\"function\":\"\"}}}}]}}";
        string manifest = WriteManifest("one.sdProfile", original);

        LegacyProfileMigrator.MigrationResult first = LegacyProfileMigrator.Migrate(Profiles, Backups, () => false,
            LegacyActionCatalog.LoadVerified(cache, SCChannel.Live));
        first.Profiles.Should().Be(0);
        first.SkipReasons[LegacyManifestConverter.SkipReason.UnavailableFunction].Should().Be(2);
        first.SkipReasons[LegacyManifestConverter.SkipReason.MissingFunction].Should().Be(1);
        File.ReadAllText(manifest).Should().Be(original);

        IReadOnlyDictionary<string, string> verified = await LegacyActionCatalog.LoadVerifiedAsync(cache, SCChannel.Live);
        verified.Should().Contain(ads, "v2|v_ads_toggle|spaceship_view").And.NotContainKey(gimbal);
        LegacyProfileMigrator.MigrationResult retry = LegacyProfileMigrator.Migrate(Profiles, Backups, () => false, verified);
        retry.Converted.Should().Be(1);
        retry.SkipReasons[LegacyManifestConverter.SkipReason.UnavailableFunction].Should().Be(1);
        retry.SkipReasons[LegacyManifestConverter.SkipReason.MissingFunction].Should().Be(1);
        File.ReadAllText(manifest).Should().Contain("v2|v_ads_toggle|spaceship_view").And.Contain(gimbal);

        string migrated = File.ReadAllText(manifest);
        LegacyProfileMigrator.Migrate(Profiles, Backups, () => false, verified).Profiles.Should().Be(0);
        File.ReadAllText(manifest).Should().Be(migrated);
    }

    [Fact]
    public void Convert_NestedActionsPreservesUtf8AndSkipsConflictingSound()
    {
        const string original = """
            {"Title":"Café","children":[{"UUID":"com.mhwlng.starcitizen.static","Settings":{"function":"player-jump","clickSound":""}},{"UUID":"com.mhwlng.starcitizen.static","Settings":{"function":"player-jump","clickSound":"old.wav","clickSoundPath":"different.wav"}},{"UUID":"com.mhwlng.starcitizen.static","Settings":{"function":"player-jump","clickSound":"old.wav","clickSoundPath":null}},{"UUID":"com.mhwlng.starcitizen.static","Settings":{"function":"player-jump","unknown":true}}]}
            """;
        byte[] source = [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(original)];
        Dictionary<string, string> catalog = new() { ["player-jump"] = "v2|jump|player" };

        LegacyManifestConverter.Conversion result = LegacyManifestConverter.Convert(source, catalog);

        result.Converted.Should().Be(1);
        result.Skipped.Should().Be(3);
        result.Bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble).Should().BeTrue();
        string expected = original.Replace(
            "\"UUID\":\"com.mhwlng.starcitizen.static\",\"Settings\":{\"function\":\"player-jump\",\"clickSound\":\"\"}",
            "\"UUID\":\"com.robdk97.scstreamdeck.adaptivekey\",\"Settings\":{\"function\":\"v2|jump|player\",\"clickSound\":\"\"}",
            StringComparison.Ordinal);
        Encoding.UTF8.GetString(result.Bytes.AsSpan(Encoding.UTF8.Preamble.Length)).Should().Be(expected);
    }

    [Fact]
    public void Migrate_LogsSkippedFunctionsAndReasonsWithoutOtherSettings()
    {
        const string original = """
            {"Name":"Diagnostic Profile\nForged line","Actions":[{"UUID":"com.mhwlng.starcitizen.static","Settings":{"function":"player-jump"}},{"UUID":"com.mhwlng.starcitizen.macro"},{"UUID":"com.mhwlng.starcitizen.static"},{"UUID":"com.mhwlng.starcitizen.static","Settings":{"function":""}},{"UUID":"com.mhwlng.starcitizen.static","Settings":{"function":"private-function"}},{"UUID":"com.mhwlng.starcitizen.static","Settings":{"function":"private-function"}},{"UUID":"com.mhwlng.starcitizen.static","Settings":{"function":"C:\\private\\secret"}},{"UUID":"com.mhwlng.starcitizen.static","Settings":{"function":"player-jump","private-setting":"private-value"}},{"UUID":"com.mhwlng.starcitizen.static","Plugin":{"UUID":"other"},"Settings":{"function":"player-jump"}},{"UUID":"com.mhwlng.starcitizen.static","Settings":{"function":"player-jump","clickSound":"private.wav","clickSoundPath":"other.wav"}}]}
            """;
        WriteManifest("private-profile.sdProfile", original);
        WriteManifest("second.sdProfile",
            "{\"Name\":\"Skipped Profile\",\"UUID\":\"com.mhwlng.starcitizen.static\",\"Settings\":{\"function\":\"\"}}");
        Dictionary<string, string> catalog = new() { ["player-jump"] = "v2|jump|player" };
        string logPath = Path.Combine(_root, "migration.log");

        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(Profiles, Backups, () => false, catalog);
        LegacyMigrationLog.WriteResult(logPath, result);

        result.Converted.Should().Be(1);
        result.Skipped.Should().Be(10);
        result.SkipReasons.Should().Contain(LegacyManifestConverter.SkipReason.UnsupportedAction, 1)
            .And.Contain(LegacyManifestConverter.SkipReason.MissingSettings, 1)
            .And.Contain(LegacyManifestConverter.SkipReason.MissingFunction, 2)
            .And.Contain(LegacyManifestConverter.SkipReason.UnavailableFunction, 3)
            .And.Contain(LegacyManifestConverter.SkipReason.UnsupportedSettings, 1)
            .And.Contain(LegacyManifestConverter.SkipReason.PluginMismatch, 1)
            .And.Contain(LegacyManifestConverter.SkipReason.ConflictingSound, 1);
        string log = File.ReadAllText(logPath);
        log.Should().Contain("profiles=1").And.Contain("mhwlngActionsConverted=1")
            .And.Contain("skipped=10").And.Contain("MissingFunction=2")
            .And.Contain("Profile name=\"Diagnostic Profile\\nForged line\"")
            .And.Contain("Profile name=\"Skipped Profile\"; changed=False")
            .And.Contain("reason=UnavailableFunction; action=static; function=\"private-function\"; count=2")
            .And.Contain("reason=UnavailableFunction; action=static; function=\"(redacted)\"; count=1")
            .And.Contain("reason=UnsupportedAction; action=macro; function=\"(not set)\"")
            .And.NotContain("Diagnostic Profile\nForged line")
            .And.NotContain("private-setting").And.NotContain("private-value")
            .And.NotContain("private.wav").And.NotContain("secret")
            .And.NotContain(result.BackupPath!);
    }

    [Fact]
    public void Migrate_LimitsSkippedActionDetailsPerProfile()
    {
        string actions = string.Join(",", Enumerable.Range(0, 101).Select(index =>
            $"{{\"UUID\":\"com.mhwlng.starcitizen.static\",\"Settings\":{{\"function\":\"player-action{index:D3}\"}}}}"));
        WriteManifest("one.sdProfile", $"{{\"Name\":\"Many\",\"Actions\":[{actions}]}}");
        string logPath = Path.Combine(_root, "migration.log");

        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(Profiles, Backups, () => false, s_emptyCatalog);
        LegacyMigrationLog.WriteResult(logPath, result);

        result.Skipped.Should().Be(101);
        string log = File.ReadAllText(logPath);
        log.Should().Contain("function=\"player-action000\"")
            .And.NotContain("function=\"player-action100\"")
            .And.Contain("additionalDistinctDetailsOmitted=1");
    }

    [Theory]
    [InlineData("{\"Name\":\"Nested profile\"}", "Nested profile")]
    [InlineData("invalid metadata", "(unnamed)")]
    public void Migrate_ReadsOptionalNameFromRootForNestedActions(string rootManifest, string expectedName)
    {
        string root = WriteManifest("one.sdProfile", rootManifest);
        string nested = Path.Combine(Path.GetDirectoryName(root)!, "Profiles", "page", "manifest.json");
        Directory.CreateDirectory(Path.GetDirectoryName(nested)!);
        File.WriteAllText(nested, "{\"UUID\":\"com.jarex985.scstreamdeck.togglekey\"}");
        string logPath = Path.Combine(_root, "migration.log");

        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(Profiles, Backups, () => false, s_emptyCatalog);
        LegacyMigrationLog.WriteResult(logPath, result);

        File.ReadAllText(nested).Should().Contain("com.robdk97.scstreamdeck.togglekey");
        File.ReadAllText(logPath).Should().Contain($"Profile name=\"{expectedName}\"");
    }

    [Fact]
    public void WriteMigrationLog_WhenUnavailable_DoesNotInterruptConversion()
    {
        Directory.CreateDirectory(_root);
        string manifest = WriteManifest("one.sdProfile", "{\"UUID\":\"com.jarex985.scstreamdeck.togglekey\"}");

        LegacyMigrationLog.WriteEvent(_root, "Started");
        LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(Profiles, Backups, () => false, s_emptyCatalog);
        LegacyMigrationLog.WriteResult(_root, result);

        File.ReadAllText(manifest).Should().Contain("com.robdk97.scstreamdeck.togglekey");
    }

    [Fact]
    public void StartupSummary_ContainsVersionAndRuntimeWithoutPaths()
    {
        string summary = SCStreamDeck.Program.StartupSummary();

        summary.Should().Contain("Starting plugin").And.Contain(System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription)
            .And.Contain(System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString())
            .And.NotContain(AppContext.BaseDirectory);
    }

    private string WriteManifest(string profile, string content)
    {
        string path = Path.Combine(Profiles, profile, "manifest.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }
}
