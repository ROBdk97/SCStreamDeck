using FluentAssertions;
using Newtonsoft.Json.Linq;
using ROBdk97.ScLocalTelemetry.Fields;
using SCStreamDeck.ActionKeys.Settings;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Telemetry;
using SCStreamDeck.Services.UI;

namespace Tests.Unit.Services.UI;

public sealed class ReferenceExporterTests
{
    [Fact]
    public async Task SaveUsesRequestedFileAndReplacesExistingContent()
    {
        string folder = Path.Combine(Path.GetTempPath(), "SCStreamDeck-ReferenceTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string path = Path.Combine(folder, "reference.md");
            (await ReferenceExporter.SaveAsync("original", path)).Should().Be(path);
            (await ReferenceExporter.SaveAsync("replacement", path)).Should().Be(path);
            (await File.ReadAllTextAsync(path)).Should().Be("replacement");
            Directory.GetFiles(folder).Should().ContainSingle().Which.Should().Be(path);
            Func<Task> invalid = () => ReferenceExporter.SaveAsync("x", "relative.md");
            await invalid.Should().ThrowAsync<IOException>();
        }
        finally
        {
            Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void BuildGroupsIdentifiersAndDistinguishesAvailabilityWithoutExportingBindings()
    {
        KeybindingAction[] actions =
        [
            new()
            {
                ActionName = "toggle_lights", MapName = "spaceship", MapLabel = "Vehicle",
                UiLabel = "Lights", UiDescription = "Switch lights", KeyboardBinding = "private-binding"
            }
        ];
        TelemetryOption field = TelemetryCatalog.GetStats(TelemetryFieldCatalog.Bundled)
            .First(option => option.Value.StartsWith("field:", StringComparison.Ordinal));
        TelemetryOption[] values = [field, new("Actor.Health", "Health", "Actor")];
        (TelemetryOption, bool?)[] commands =
        [
            (new("toggle_lights", "Lights", "Vehicle"), true),
            (new("wave", "Wave", "Emotes"), null),
            (new("unsupported", "Other", "Emotes"), false)
        ];

        string output = ReferenceExporter.Build(SCChannel.Live, true, actions, values, commands,
            DateTimeOffset.UnixEpoch);

        output.Should().Contain("### Vehicle").And.Contain("### Actor").And.Contain("### Emotes")
            .And.Contain("v2|toggle_lights|spaceship").And.Contain(field.Value)
            .And.Contain("Switch lights").And.Contain("| Available |").And.Contain("| Unknown |")
            .And.Contain("| Unavailable |").And.NotContain("private-binding");
        output.Should().Contain("com.robdk97.scstreamdeck.togglekey").And.Contain("directTelemetryToggle")
            .And.Contain("telemetryDialMode").And.NotContain("com.robdk97.scstreamdeck.telemetrytoggle")
            .And.NotContain("com.robdk97.scstreamdeck.telemetrydial");
        output.Should().Contain("pressActions").And.Contain("\"delayMs\": 0").And.Contain("0-2000 ms");
    }

    [Fact]
    public void BuildExplainsMissingGameDataAndEscapesTableContent()
    {
        KeybindingAction[] actions =
        [
            new() { ActionName = "test", MapName = "map", MapLabel = "Group", UiLabel = "A|B\nC" }
        ];
        string output = ReferenceExporter.Build(SCChannel.Ptu, false, actions, [], [], DateTimeOffset.UnixEpoch);
        output.Should().Contain("keybinding data not loaded").And.Contain(@"A\|B C")
            .And.Contain("bundled fallback").And.Contain("only advertised actions");
    }

    [Fact]
    public void BuildGeneratesCurrentBaseSettingsAndExplainsExtensionDataWithoutBindings()
    {
        KeybindingAction[] actions =
        [
            new()
            {
                ActionName = "look", MapName = "flight", UiLabel = "Look",
                KeyboardBinding = "private-key", MouseBinding = "lshift+maxis_x"
            }
        ];
        string output = ReferenceExporter.Build(SCChannel.Live, true, actions, [], [], DateTimeOffset.UnixEpoch);

        foreach (JProperty property in JObject.FromObject(new FunctionSettings()).Properties()
                     .Concat(JObject.FromObject(new DialSettings()).Properties()))
            output.Should().Contain($"\"{property.Name}\":");

        output.Should().Contain("\"axisSensitivity\": 1")
            .And.Contain("telemetryDialMode` takes precedence")
            .And.Contain("empty touch overrides inherit")
            .And.Contain("empty touch areas do nothing")
            .And.Contain("`fieldDisplay`").And.Contain("`telemetryRules`")
            .And.Contain("`dialInstrumentDesign`").And.Contain("extension data")
            .And.NotContain("private-key").And.NotContain("lshift+maxis_x");
    }

    [Fact]
    public void BuildDescribesCurrentActionModesAndRulePrecedence()
    {
        string output = ReferenceExporter.Build(SCChannel.Live, false, [], [], [], DateTimeOffset.UnixEpoch);

        output.Should().Contain("com.robdk97.scstreamdeck.controlpanel")
            .And.Contain("first matching rule")
            .And.Contain("A sequence takes precedence over that rule's single press action")
            .And.Contain("Unknown state prevents the request")
            .And.Contain("threshold defaults to 1 second and is clamped to 0.2-10 seconds")
            .And.Contain("up to 16 distinct telemetry value IDs")
            .And.Contain("when actions are enabled")
            .And.Contain("Other functions sharing that input may also respond")
            .And.Contain("personal bindings are not exported");
    }
}
