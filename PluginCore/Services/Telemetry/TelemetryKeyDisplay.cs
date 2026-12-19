using BarRaider.SdTools.Wrappers;

namespace SCStreamDeck.Services.Telemetry;

internal readonly record struct TelemetryKeyDisplay(string Title, uint? State)
{
    public static TelemetryKeyDisplay Create(
        TelemetryDisplaySettings settings,
        TelemetryOption? option,
        bool toggle,
        bool? state,
        string value,
        TitleParameters? titleParameters)
    {
        string label = settings.ShowLabel && option != null ? TelemetryCatalog.GetDisplayLabel(option, toggle) : "";
        string displayValue = !toggle || settings.ShowValue || !state.HasValue ? value : "";
        string title = label.Length == 0 && displayValue.Length == 0
            ? ""
            : TelemetryTitleFormatter.Format(label, displayValue, titleParameters);
        return new TelemetryKeyDisplay(title, toggle ? state == true ? 1u : 0u : null);
    }

    public bool NeedsStateUpdate(TelemetryKeyDisplay? previous) =>
        State.HasValue && (!previous.HasValue || previous.Value.State != State);
}
