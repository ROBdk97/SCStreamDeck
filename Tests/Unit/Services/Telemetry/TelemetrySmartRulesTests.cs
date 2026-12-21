using FluentAssertions;
using Newtonsoft.Json.Linq;
using ROBdk97.ScLocalTelemetry.Fields;
using ROBdk97.ScLocalTelemetry.Models;
using SCStreamDeck.ActionKeys;
using SCStreamDeck.Common;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Keybinding;
using SCStreamDeck.Services.Telemetry;
using SCStreamDeck.Services.UI;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetrySmartRulesTests
{
    [Fact]
    public void RuleFunctionOptionsResolveDistinctMapsAndKeepUnambiguousLegacyNames()
    {
        KeybindingDataFile data = new()
        {
            Actions =
            [
                new() { Name = "shared", MapName = "flight", Label = "Shared", Bindings = new() { Keyboard = "a" } },
                new() { Name = "shared", MapName = "vehicle", Label = "Shared", Bindings = new() { Keyboard = "b" } },
                new() { Name = "unique", MapName = "flight", Label = "Unique", Bindings = new() { Keyboard = "c" } }
            ]
        };
        KeybindingLoaderService loader = new(new SystemFileSystem());
        loader.LoadKeybindings(data).Should().BeTrue();
        JArray options = AdaptiveKey.BuildRuleFunctions(loader.GetAllActions());
        options.Select(item => (string)item["value"]!).Should().BeEquivalentTo(
            ["v2|shared|flight", "v2|shared|vehicle", "v2|unique|flight"]);
        foreach (JToken item in options)
            loader.TryGetAction((string)item["value"]!, out _).Should().BeTrue();
        loader.TryGetAction("shared", out _).Should().BeFalse();
        loader.TryGetAction("unique", out _).Should().BeTrue();
        options.Single(item => (string)item["value"]! == "v2|unique|flight")["legacyValue"]!.Value<string>()
            .Should().Be("unique");
        options.Where(item => ((string)item["value"]!).StartsWith("v2|shared|", StringComparison.Ordinal))
            .Should().OnlyContain(item => (string?)item["legacyValue"] == null);
    }

    [Fact]
    public void RuleAppearanceIsOptInAndFollowsFirstMatchingRule()
    {
        TelemetryDisplayRule[] rules = TelemetrySmartRules.Read(JArray.Parse("""
            [{"text":"low","imagePath":"C:\\icons\\low.png","blink":true,
              "conditions":[{"field":"field:health","operator":"lt","value":"20"}]},
             {"text":"normal","conditions":[{"field":"field:health","operator":"ge","value":"20"}]}]
            """));
        TelemetryRuleResult? low = TelemetrySmartRules.Evaluate(rules, Snapshot(10));
        low!.ImagePath.Should().Be(@"C:\icons\low.png");
        low.Blink.Should().BeTrue();
        TelemetryRuleResult? normal = TelemetrySmartRules.Evaluate(rules, Snapshot(30));
        normal!.ImagePath.Should().BeEmpty();
        normal.Blink.Should().BeFalse();
    }

    [Fact]
    public void BlinkingResetsOnRuleChangeAndStopsWhenDisabledOrDisposed()
    {
        int changes = 0;
        using TelemetryRuleBlink blink = new(() => changes++, TimeSpan.FromDays(1));
        blink.Tick();
        changes.Should().Be(0);
        blink.Configure(1);
        blink.Visible.Should().BeTrue();
        blink.Tick();
        blink.Visible.Should().BeFalse();
        blink.Configure(1);
        blink.Visible.Should().BeFalse();
        blink.Configure(2);
        blink.Visible.Should().BeTrue();
        blink.Tick();
        blink.Configure(null);
        blink.Visible.Should().BeTrue();
        blink.Tick();
        blink.Dispose();
        blink.Configure(1);
        blink.Tick();
        changes.Should().Be(2);
    }

    [Fact]
    public async Task RuleImagesAreOptionalBoundedAndReloadChangedFiles()
    {
        string path = Path.Combine(Path.GetTempPath(), $"scsd-rule-{Guid.NewGuid():N}.png");
        byte[] png = [137, 80, 78, 71, 13, 10, 26, 10, 1];
        try
        {
            TelemetryRuleImageSource source = new();
            (await source.ReadAsync(null, CancellationToken.None)).Should().BeNull();
            (await source.ReadAsync("relative.png", CancellationToken.None)).Should().BeNull();
            await File.WriteAllBytesAsync(path, png);
            (await source.ReadAsync(path, CancellationToken.None)).Should().Be("data:image/png;base64," + Convert.ToBase64String(png));
            byte[] jpeg = [255, 216, 255, 1, 2];
            await File.WriteAllBytesAsync(path, jpeg);
            (await source.ReadAsync(path, CancellationToken.None)).Should().Be("data:image/jpeg;base64," + Convert.ToBase64String(jpeg));
            await File.WriteAllBytesAsync(path, [1, 2, 3]);
            (await source.ReadAsync(path, CancellationToken.None)).Should().BeNull();
            await using (FileStream oversized = new(path, FileMode.Create, FileAccess.Write, FileShare.None))
                oversized.SetLength(8 * 1024 * 1024 + 1);
            (await source.ReadAsync(path, CancellationToken.None)).Should().BeNull();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.ReadAsync(path, new CancellationToken(true)));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task EmbeddedRuleImageSurvivesSettingsRoundTripAndRejectsInvalidData()
    {
        byte[] png = [137, 80, 78, 71, 13, 10, 26, 10, 1];
        string image = "data:image/png;base64," + Convert.ToBase64String(png);
        JObject setting = new()
        {
            ["imagePath"] = image,
            ["conditions"] = new JArray
        {
            new JObject { ["field"] = "field:health", ["operator"] = "lt", ["value"] = "20" }
        }
        };
        JArray imported = JArray.Parse(new JArray(setting).ToString());
        TelemetryRuleResult rule = TelemetrySmartRules.Evaluate(TelemetrySmartRules.Read(imported), Snapshot(10))!;
        TelemetryRuleImageSource source = new();
        (await source.ReadAsync(rule.ImagePath, CancellationToken.None)).Should().Be(image);
        (await source.ReadAsync("data:image/png;base64,invalid!", CancellationToken.None)).Should().BeNull();
        (await source.ReadAsync("data:image/png;base64," + Convert.ToBase64String([1, 2, 3]),
            CancellationToken.None)).Should().BeNull();
        (await source.ReadAsync("data:image/svg+xml;base64," + Convert.ToBase64String(png),
            CancellationToken.None)).Should().BeNull();
        (await source.ReadAsync("data:image/png;base64," + new string('A', 256 * 1024),
            CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public void SequenceIsOptionalBoundedAndInvalidEntriesNeverBecomePartialActions()
    {
        TelemetryDisplayRule[] rules = TelemetrySmartRules.Read(JArray.Parse("""
                [{"conditions":[{"field":"field:health","operator":"lt","value":"20"}],
                  "pressActions":[{"type":"function","value":"lights","delayMs":0},
                                  {"type":"telemetry","value":"wave","delayMs":250}]}]
                """));
        TelemetryRuleSequence sequence = TelemetrySmartRules.Evaluate(rules, Snapshot(10))!.Sequence!;
        sequence.Valid.Should().BeTrue();
        sequence.Steps.Should().Equal(new TelemetryRuleActionStep("function", "lights", 0),
            new TelemetryRuleActionStep("telemetry", "wave", 250));
        foreach (string invalid in new[]
                 {
                         """[{"type":"function","value":"lights"},{"type":"invalid","value":"x"}]""",
                         """[{"type":"function","value":"lights","delayMs":2001}]""",
                         """[{"type":"function","value":"lights","delayMs":"200"}]""",
                         """[{"type":"function","value":"lights","delayMs":99999999999999999999999999}]"""
                     })
        {
            JObject item = JObject.Parse("""{"conditions":[{"field":"field:health","operator":"lt","value":"20"}]}""");
            item["pressActions"] = JArray.Parse(invalid);
            TelemetryRuleSequence rejected = TelemetrySmartRules.Evaluate(TelemetrySmartRules.Read(new JArray(item)), Snapshot(10))!.Sequence!;
            rejected.Valid.Should().BeFalse();
            rejected.Steps.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task SequenceExecutesInOrderStopsOnFailureAndRejectsConcurrentPresses()
    {
        TelemetryRuleSequenceExecutor executor = new();
        TelemetryRuleSequence sequence = new(
            [new("function", "first", 0), new("telemetry", "second", 0), new("function", "third", 0)], true);
        TaskCompletionSource<bool> first = new(TaskCreationOptions.RunContinuationsAsynchronously);
        List<string> calls = [];
        async Task<bool> Send(TelemetryRuleActionStep step, CancellationToken _)
        {
            calls.Add(step.Value);
            return step.Value == "first" ? await first.Task : step.Value != "second";
        }
        Task<bool> running = executor.ExecuteAsync(sequence, Send, CancellationToken.None);
        executor.IsRunning.Should().BeTrue();
        (await executor.ExecuteAsync(sequence, Send, CancellationToken.None)).Should().BeFalse();
        first.SetResult(true);
        (await running).Should().BeFalse();
        calls.Should().Equal("first", "second");
        executor.IsRunning.Should().BeFalse();
        (await executor.ExecuteAsync(new TelemetryRuleSequence([], false), Send, CancellationToken.None)).Should().BeFalse();
        calls.Should().HaveCount(2);
    }

    [Fact]
    public async Task CancelledSequenceDoesNotRunFollowingActions()
    {
        TelemetryRuleSequenceExecutor executor = new();
        using CancellationTokenSource stop = new();
        TelemetryRuleSequence sequence = new([new("function", "first", 0), new("function", "second", 1000)], true);
        List<string> calls = [];
        Task<bool> Run(TelemetryRuleActionStep step, CancellationToken _)
        {
            calls.Add(step.Value);
            stop.Cancel();
            return Task.FromResult(true);
        }
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => executor.ExecuteAsync(sequence, Run, stop.Token));
        calls.Should().Equal("first");
        executor.IsRunning.Should().BeFalse();
    }
    [Fact]
    public void FirstMatchingRuleUsesAllOrAnyConditions()
    {
        TelemetryDisplayRule[] rules = TelemetrySmartRules.Read(JArray.Parse("""
            [
              {"match":"all","text":"critical","conditions":[
                {"field":"field:health","operator":"lt","value":"20"},
                {"field":"field:active","operator":"eq","value":"true"}]},
              {"match":"any","text":"warning","conditions":[
                {"field":"field:health","operator":"lt","value":"40"},
                {"field":"field:status","operator":"eq","value":"danger"}]}
            ]
            """));
        TelemetrySnapshot snapshot = TelemetrySnapshot.Empty with
        {
            Fields = new Dictionary<string, object?>
            {
                ["health"] = new Gauge(15, 100),
                ["active"] = true,
                ["status"] = "safe"
            }
        };
        TelemetrySmartRules.Evaluate(rules, snapshot)?.Text.Should().Be("critical");
        snapshot = snapshot with { Fields = new Dictionary<string, object?> { ["health"] = new Gauge(30, 100) } };
        TelemetrySmartRules.Evaluate(rules, snapshot)?.Text.Should().Be("warning");
        snapshot = snapshot with { Fields = new Dictionary<string, object?> { ["health"] = new Gauge(70, 100) } };
        TelemetrySmartRules.Evaluate(rules, snapshot).Should().BeNull();
    }

    [Fact]
    public void MissingValuesAndMalformedConditionsDoNotMatch()
    {
        TelemetryDisplayRule[] rules = TelemetrySmartRules.Read(JArray.Parse("""
            [{"match":"all","text":"bad","conditions":[{"field":"field:missing","operator":"ne","value":"0"}]},
             {"match":{},"text":[],"conditions":[{"field":[],"operator":"eq","value":"1"}]}]
            """));
        TelemetrySmartRules.Evaluate(rules, TelemetrySnapshot.Empty).Should().BeNull();
    }

    [Fact]
    public void MatchingRuleExpandsFieldValuesAndPreservesUnknownValuesAsUnavailable()
    {
        TelemetryDisplayRule[] rules = TelemetrySmartRules.Read(JArray.Parse("""
            [{"text":"Heart {field:actor.vitals.heart_rate} / {field:future.value}",
              "conditions":[{"field":"field:actor.vitals.heart_rate","operator":"ge","value":"80"}]}]
            """));
        TelemetrySnapshot snapshot = TelemetrySnapshot.Empty with
        {
            Fields = new Dictionary<string, object?> { ["actor.vitals.heart_rate"] = 90f }
        };

        string? text = TelemetrySmartRules.Evaluate(rules, snapshot)?.Text;
        text.Should().Contain("90").And.Contain("--");
    }

    [Fact]
    public void PressActionsAreOptInOnFirstMatchingRuleAndValidateTheirType()
    {
        TelemetryDisplayRule[] rules = TelemetrySmartRules.Read(JArray.Parse("""
            [
              {"text":"default","conditions":[{"field":"field:health","operator":"lt","value":"20"}]},
              {"text":"function","pressActionType":"function","pressActionValue":"flight_ready",
               "conditions":[{"field":"field:health","operator":"lt","value":"50"}]},
              {"text":"telemetry","pressActionType":"telemetry","pressActionValue":"emote_wave",
               "conditions":[{"field":"field:health","operator":"ge","value":"50"}]},
              {"text":"invalid","pressActionType":"other","pressActionValue":"ignored",
               "conditions":[{"field":"field:health","operator":"eq","value":"90"}]}
            ]
            """));

        TelemetryRuleResult? result = TelemetrySmartRules.Evaluate(rules, Snapshot(10));
        result?.Text.Should().Be("default");
        result?.PressAction.Should().BeNull();

        result = TelemetrySmartRules.Evaluate(rules, Snapshot(30));
        result?.PressAction.Should().Be(new TelemetryRulePressAction("function", "flight_ready"));

        result = TelemetrySmartRules.Evaluate(rules, Snapshot(80));
        result?.PressAction.Should().Be(new TelemetryRulePressAction("telemetry", "emote_wave"));

        result = TelemetrySmartRules.Evaluate([rules[3]], Snapshot(90));
        result?.PressAction.Should().BeNull();
    }

    [Fact]
    public void RuleAccentsUseCurrentThemeAndUnavailableReadingsRemainUnavailable()
    {
        TelemetryDisplayRule[] rules = TelemetrySmartRules.Read(JArray.Parse("""
            [{"text":"Status","accent":"critical","conditions":[{"field":"field:health","operator":"lt","value":"20"}]},
             {"text":"Status","accent":"warning","conditions":[{"field":"field:health","operator":"lt","value":"50"}]},
             {"text":"Status","accent":{},"conditions":[{"field":"field:health","operator":"ge","value":"50"}]}]
            """));
        TelemetrySnapshot Snapshot(int health) => TelemetrySnapshot.Empty with
        {
            Fields = new Dictionary<string, object?> { ["health"] = health }
        };
        TelemetryRuleResult? critical = TelemetrySmartRules.Evaluate(rules, Snapshot(10));
        TelemetryRuleResult? warning = TelemetrySmartRules.Evaluate(rules, Snapshot(30));
        critical.Should().NotBe(warning);
        critical!.Text.Should().Be(warning!.Text);
        InstrumentPalette blue = new("#112233", "#445566", "#778899", "#aabbcc");
        InstrumentPalette gold = new("#aabb00", "#ccdd00", "#eeff00", "#abcdef");
        TelemetrySeverity selected = AdaptiveKey.RuleAccent(critical, TelemetrySeverity.Normal);
        selected.Should().Be(TelemetrySeverity.Critical);
        TelemetryKeyFace.Create(false, null, "10", 0.1, selected, blue).Accent.Should().Be("#aabbcc");
        TelemetryKeyFace.Create(false, null, "10", 0.1, selected, gold).Accent.Should().Be("#abcdef");
        AdaptiveKey.RuleAccent(warning, TelemetrySeverity.Normal).Should().Be(TelemetrySeverity.Warning);
        AdaptiveKey.RuleAccent(TelemetrySmartRules.Evaluate(rules, Snapshot(80)), TelemetrySeverity.Danger)
            .Should().Be(TelemetrySeverity.Danger);
        AdaptiveKey.RuleAccent(critical, TelemetrySeverity.Unavailable).Should().Be(TelemetrySeverity.Unavailable);
    }

    [Fact]
    public void SoundsPlayOncePerObservedFirstRuleEntryNotOnTextOrSettingsRefresh()
    {
        const string json = """
            [{"text":"Health {field:health}","soundPath":"low.wav","conditions":[{"field":"field:health","operator":"lt","value":"20"}]},
             {"text":"Health {field:health}","soundPath":"medium.wav","conditions":[{"field":"field:health","operator":"lt","value":"50"}]}]
            """;
        TelemetryDisplayRule[] Read() => TelemetrySmartRules.Read(JArray.Parse(json));
        TelemetrySnapshot current = Snapshot(80);
        TelemetrySnapshot GetSnapshot() => current;
        List<string> sounds = [];
        using TelemetryRuleSoundTracker tracker = new(sounds.Add);
        tracker.Configure(true, Read(), GetSnapshot);
        tracker.Observe(GetSnapshot, CancellationToken.None);
        current = Snapshot(30);
        tracker.Observe(GetSnapshot, CancellationToken.None);
        current = Snapshot(35);
        tracker.Observe(GetSnapshot, CancellationToken.None);
        tracker.Configure(true, Read(), GetSnapshot);
        tracker.Observe(GetSnapshot, CancellationToken.None);
        current = Snapshot(10);
        tracker.Observe(GetSnapshot, CancellationToken.None);
        current = Snapshot(30);
        tracker.Observe(GetSnapshot, CancellationToken.None);
        current = Snapshot(80);
        tracker.Observe(GetSnapshot, CancellationToken.None);
        current = Snapshot(30);
        tracker.Observe(GetSnapshot, CancellationToken.None);
        sounds.Should().Equal("medium.wav", "low.wav", "medium.wav", "medium.wav");
    }

    [Fact]
    public void RuleSoundsAreOptInAndConfigurationChangesEstablishSilentBaseline()
    {
        TelemetryDisplayRule[] rules = TelemetrySmartRules.Read(JArray.Parse("""
            [{"text":"silent","conditions":[{"field":"field:health","operator":"lt","value":"20"}]},
             {"text":"sound","soundPath":"warning.mp3","conditions":[{"field":"field:health","operator":"lt","value":"50"}]}]
            """));
        TelemetrySnapshot current = Snapshot(30);
        TelemetrySnapshot GetSnapshot() => current;
        List<string> sounds = [];
        using TelemetryRuleSoundTracker tracker = new(sounds.Add);
        tracker.Configure(true, rules, GetSnapshot);
        tracker.Observe(GetSnapshot, CancellationToken.None);
        tracker.Configure(false, rules, GetSnapshot);
        current = Snapshot(10);
        tracker.Observe(GetSnapshot, CancellationToken.None);
        tracker.Configure(true, rules, GetSnapshot);
        tracker.Observe(GetSnapshot, CancellationToken.None);
        current = Snapshot(30);
        tracker.Observe(GetSnapshot, CancellationToken.None);
        current = Snapshot(10);
        tracker.Observe(GetSnapshot, CancellationToken.None);
        sounds.Should().Equal("warning.mp3");

        tracker.Configure(true, rules.Reverse().ToArray(), GetSnapshot);
        tracker.Observe(GetSnapshot, CancellationToken.None);
        sounds.Should().Equal("warning.mp3");
    }

    [Fact]
    public void CancelledOrDisposedTrackerNeverStartsPlayback()
    {
        TelemetryDisplayRule[] rules = TelemetrySmartRules.Read(JArray.Parse("""
            [{"soundPath":"alert.wav","conditions":[{"field":"field:health","operator":"lt","value":"20"}]}]
            """));
        TelemetrySnapshot current = Snapshot(80);
        TelemetrySnapshot GetSnapshot() => current;
        List<string> sounds = [];
        TelemetryRuleSoundTracker tracker = new(sounds.Add);
        tracker.Configure(true, rules, GetSnapshot);
        current = Snapshot(10);
        tracker.Observe(GetSnapshot, new CancellationToken(true));
        tracker.Dispose();
        tracker.Observe(GetSnapshot, CancellationToken.None);
        tracker.Configure(true, rules, GetSnapshot);
        sounds.Should().BeEmpty();
    }

    [Fact]
    public async Task DisposalWaitsForInFlightStartAndPreventsFurtherPlayback()
    {
        TelemetryDisplayRule[] rules = TelemetrySmartRules.Read(JArray.Parse("""
            [{"soundPath":"alert.wav","conditions":[{"field":"field:health","operator":"lt","value":"20"}]}]
            """));
        TelemetrySnapshot current = Snapshot(80);
        TelemetrySnapshot GetSnapshot() => current;
        using ManualResetEventSlim started = new();
        using ManualResetEventSlim release = new();
        int plays = 0;
        TelemetryRuleSoundTracker tracker = new(_ =>
        {
            Interlocked.Increment(ref plays);
            started.Set();
            release.Wait(TimeSpan.FromSeconds(5));
        });
        tracker.Configure(true, rules, GetSnapshot);
        current = Snapshot(10);
        Task observing = Task.Run(() => tracker.Observe(GetSnapshot, CancellationToken.None));
        try
        {
            started.Wait(TimeSpan.FromSeconds(5)).Should().BeTrue();
            Task disposing = Task.Run(tracker.Dispose);
            release.Set();
            await Task.WhenAll(observing, disposing).WaitAsync(TimeSpan.FromSeconds(5));
            current = Snapshot(80);
            tracker.Observe(GetSnapshot, CancellationToken.None);
            current = Snapshot(10);
            tracker.Observe(GetSnapshot, CancellationToken.None);
            plays.Should().Be(1);
        }
        finally
        {
            release.Set();
            await observing.WaitAsync(TimeSpan.FromSeconds(5));
            tracker.Dispose();
        }
    }

    private static TelemetrySnapshot Snapshot(int health) => TelemetrySnapshot.Empty with
    {
        Fields = new Dictionary<string, object?> { ["health"] = health }
    };
}
