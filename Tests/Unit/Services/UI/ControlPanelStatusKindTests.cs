using FluentAssertions;
using SCStreamDeck.ActionKeys;

namespace Tests.Unit.Services.UI;

public sealed class ControlPanelStatusKindTests
{
    [Theory]
    [InlineData(true, "scanProfileActions", "profileActions")]
    [InlineData(true, "updateProfileActions", "profileActions")]
    [InlineData(true, "scanTelemetryStatProfiles", "telemetryStats")]
    [InlineData(true, "migrateTelemetryStatProfiles", "telemetryStats")]
    [InlineData(false, null, "legacy")]
    public void MigrationStatusKind_PreservesLegacyEventKind(
        bool updateProfileActions, string? requestEvent, string expected)
    {
        ControlPanelKey.GetMigrationStatusKind(updateProfileActions, requestEvent)
            .Should().Be(expected);
    }
}
