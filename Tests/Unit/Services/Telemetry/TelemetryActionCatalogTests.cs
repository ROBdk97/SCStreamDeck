using FluentAssertions;
using ROBdk97.ScLocalTelemetry.Actions;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Telemetry;

namespace Tests.Unit.Services.Telemetry;

public sealed class TelemetryActionCatalogTests
{
    [Fact]
    public void OfflinePickerIncludesEmotesAndPreservesAnUnknownSavedSelection()
    {
        TelemetryOption[] options = TelemetryActionCatalog.GetOptions([],
            [new KeybindingAction { ActionName = "emote_wave", MapName = "player_emotes" }], "future_emote");

        options.Should().Contain(option => option.Value == "emote_wave" &&
            option.Text == "Wave" && option.Group == "Player Emotes");
        options.Should().Contain(option => option.Value == "future_emote");
        options.Should().OnlyHaveUniqueItems(option => option.Value);
    }

    [Fact]
    public void PickerIncludesNewlyDiscoveredActionsWithoutDuplicatingKnownOnes()
    {
        TelemetryOption[] options = TelemetryActionCatalog.GetOptions(
            [new GameAction("future_emote", "player_emotes", false),
             new GameAction("emote_wave", "player_emotes", false)],
            [new KeybindingAction { ActionName = "emote_wave", MapName = "player_emotes" }], "future_emote");

        options.Should().ContainSingle(option => option.Value == "future_emote")
            .Which.Group.Should().Be("Player Emotes");
        options.Should().ContainSingle(option => option.Value == "emote_wave");
    }
}
