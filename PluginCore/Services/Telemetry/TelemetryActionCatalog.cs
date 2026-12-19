using System.Globalization;
using ROBdk97.ScLocalTelemetry.Actions;
using SCStreamDeck.Models;

namespace SCStreamDeck.Services.Telemetry;

internal static class TelemetryActionCatalog
{
    public static TelemetryOption[] GetOptions(IEnumerable<GameAction> discovered,
        IEnumerable<KeybindingAction> cached, string? selected) =>
        cached.Select(action => new TelemetryOption(action.ActionName,
                string.IsNullOrWhiteSpace(action.UiLabel) ? Label(action.ActionName) : action.UiLabel,
                string.IsNullOrWhiteSpace(action.MapLabel) ? Humanize(action.MapName) : action.MapLabel))
            .Concat(discovered.Select(action =>
                new TelemetryOption(action.Name, Label(action.Name), Humanize(action.Category))))
            .Concat(string.IsNullOrWhiteSpace(selected) ? [] :
                [new TelemetryOption(selected, Label(selected), "")])
            .GroupBy(option => option.Value, StringComparer.Ordinal)
            .Select(group => group.FirstOrDefault(option => option.Group.Length > 0) ?? group.First())
            .OrderBy(option => option.Group, StringComparer.OrdinalIgnoreCase)
            .ThenBy(option => option.Text, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public static string Label(string action)
    {
        string name = action.StartsWith("emote_cs_", StringComparison.Ordinal) ? action[9..]
            : action.StartsWith("emote_", StringComparison.Ordinal) ? action[6..] : action;
        return name switch
        {
            "atease" => "At Ease",
            "launch" => "Confirm Launch",
            _ => Humanize(name)
        };
    }

    private static string Humanize(string text) =>
        CultureInfo.InvariantCulture.TextInfo.ToTitleCase(text.Replace('_', ' '));
}
