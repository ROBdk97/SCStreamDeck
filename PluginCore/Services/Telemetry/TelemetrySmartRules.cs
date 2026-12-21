using System.Globalization;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using ROBdk97.ScLocalTelemetry.Fields;
using ROBdk97.ScLocalTelemetry.Models;

namespace SCStreamDeck.Services.Telemetry;

internal sealed record TelemetryDisplayCondition(string Field, string Operator, string Value);

internal sealed record TelemetryRulePressAction(string Type, string Value);

internal sealed record TelemetryRuleActionStep(string Type, string Value, int DelayMs);

internal sealed record TelemetryRuleSequence(TelemetryRuleActionStep[] Steps, bool Valid);

internal sealed record TelemetryDisplayRule(bool MatchAny, string Text, TelemetryDisplayCondition[] Conditions,
    TelemetrySeverity? Accent, string SoundPath, TelemetryRulePressAction? PressAction, string ImagePath, bool Blink,
    TelemetryRuleSequence? Sequence);

internal sealed record TelemetryRuleResult(int Index, string Text, TelemetrySeverity? Accent, string SoundPath,
    TelemetryRulePressAction? PressAction, string ImagePath, bool Blink, TelemetryRuleSequence? Sequence);

internal static partial class TelemetrySmartRules
{
    [GeneratedRegex(@"\{(field:[a-zA-Z0-9_.\[\]]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex FieldPlaceholder();

    internal static TelemetryDisplayRule[] Read(JToken? value)
    {
        if (value is not JArray rules) return [];
        return rules.OfType<JObject>().Take(32).Select(rule =>
        {
            TelemetryDisplayCondition[] conditions = (rule["conditions"] as JArray ?? [])
                .OfType<JObject>().Take(8).Select(condition => new TelemetryDisplayCondition(
                    Text(condition["field"]),
                    Text(condition["operator"]),
                    Text(condition["value"]))).ToArray();
            TelemetrySeverity? accent = Text(rule["accent"]) switch
            {
                "normal" => TelemetrySeverity.Normal,
                "warning" => TelemetrySeverity.Warning,
                "danger" => TelemetrySeverity.Danger,
                "critical" => TelemetrySeverity.Critical,
                _ => null
            };
            string pressActionType = Text(rule["pressActionType"]);
            string pressActionValue = Text(rule["pressActionValue"]);
            TelemetryRulePressAction? pressAction = pressActionType is "function" or "telemetry" &&
                !string.IsNullOrWhiteSpace(pressActionValue)
                    ? new TelemetryRulePressAction(pressActionType, pressActionValue)
                    : null;
            TelemetryRuleSequence? sequence = ReadSequence(rule["pressActions"]);
            return new TelemetryDisplayRule(Text(rule["match"]) == "any", Text(rule["text"]), conditions, accent,
                Text(rule["soundPath"]), pressAction, Text(rule["imagePath"]),
                rule["blink"] is { Type: JTokenType.Boolean } blink && blink.Value<bool>(), sequence);
        }).ToArray();
    }

    private static TelemetryRuleSequence? ReadSequence(JToken? value)
    {
        if (value == null || value is JArray { Count: 0 }) return null;
        if (value is not JArray actions || actions.Count > 8)
            return new TelemetryRuleSequence([], false);
        List<TelemetryRuleActionStep> steps = [];
        foreach (JToken action in actions)
        {
            if (action is not JObject item) return new TelemetryRuleSequence([], false);
            string type = Text(item["type"]);
            string actionValue = Text(item["value"]);
            JToken? delayValue = item["delayMs"];
            bool delayValid = delayValue == null || delayValue.Type == JTokenType.Integer &&
                long.TryParse(delayValue.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out _);
            long delay = delayValue == null ? 0 :
                long.TryParse(delayValue.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed) ? parsed : -1;
            if (type is not ("function" or "telemetry") || string.IsNullOrWhiteSpace(actionValue) ||
                !delayValid || delay is < 0 or > 2000)
                return new TelemetryRuleSequence([], false);
            steps.Add(new TelemetryRuleActionStep(type, actionValue, (int)delay));
        }
        return new TelemetryRuleSequence(steps.ToArray(), true);
    }

    private static string Text(JToken? value) => value is { Type: JTokenType.String } ? value.Value<string>() ?? "" : "";

    internal static TelemetryRuleResult? Evaluate(TelemetryDisplayRule[] rules, TelemetrySnapshot snapshot)
    {
        for (int index = 0; index < rules.Length; index++)
        {
            TelemetryDisplayRule rule = rules[index];
            if (rule.Conditions.Length == 0) continue;
            bool matches = rule.MatchAny
                ? rule.Conditions.Any(condition => Matches(condition, snapshot))
                : rule.Conditions.All(condition => Matches(condition, snapshot));
            if (!matches) continue;
            return new TelemetryRuleResult(index, FieldPlaceholder().Replace(rule.Text,
                match => TelemetryCatalog.GetStat(match.Groups[1].Value, snapshot)), rule.Accent, rule.SoundPath,
                rule.PressAction, rule.ImagePath, rule.Blink, rule.Sequence);
        }

        return null;
    }

    private static bool Matches(TelemetryDisplayCondition condition, TelemetrySnapshot snapshot)
    {
        if (!condition.Field.StartsWith("field:", StringComparison.Ordinal) ||
            snapshot.Fields?.TryGetValue(condition.Field["field:".Length..], out object? value) != true ||
            value == null) return false;
        if (value is Gauge gauge) value = gauge.Current;
        if (TryNumber(value, out double actual) &&
            double.TryParse(condition.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double expected) &&
            double.IsFinite(expected))
        {
            return condition.Operator switch
            {
                "eq" => actual == expected,
                "ne" => actual != expected,
                "lt" => actual < expected,
                "le" => actual <= expected,
                "gt" => actual > expected,
                "ge" => actual >= expected,
                _ => false
            };
        }
        string? text = value switch
        {
            string s => s,
            bool b => b ? "true" : "false",
            Enum e => e.ToString(),
            _ => null
        };
        if (text == null) return false;
        bool equal = string.Equals(text, condition.Value, StringComparison.OrdinalIgnoreCase);
        return condition.Operator switch { "eq" => equal, "ne" => !equal, _ => false };
    }

    private static bool TryNumber(object value, out double result)
    {
        result = value switch
        {
            byte n => n,
            sbyte n => n,
            short n => n,
            ushort n => n,
            int n => n,
            uint n => n,
            long n => n,
            ulong n => n,
            float n => n,
            double n => n,
            decimal n => (double)n,
            _ => double.NaN
        };
        return double.IsFinite(result);
    }
}

internal sealed class TelemetryRuleSoundTracker(Action<string> play) : IDisposable
{
    private readonly object _gate = new();
    private TelemetryDisplayRule[] _rules = [];
    private bool _enabled;
    private int? _active;
    private bool _configured;
    private bool _disposed;

    internal void Configure(bool enabled, TelemetryDisplayRule[] rules, Func<TelemetrySnapshot> snapshot)
    {
        lock (_gate)
        {
            if (_disposed || (_configured && enabled == _enabled && SameRules(_rules, rules))) return;
            _enabled = enabled;
            _rules = rules;
            _active = enabled ? TelemetrySmartRules.Evaluate(rules, snapshot())?.Index : null;
            _configured = true;
        }
    }

    internal void Observe(Func<TelemetrySnapshot> snapshot, CancellationToken token)
    {
        lock (_gate)
        {
            if (_disposed || !_configured || token.IsCancellationRequested) return;
            TelemetryRuleResult? result = _enabled ? TelemetrySmartRules.Evaluate(_rules, snapshot()) : null;
            int? next = result?.Index;
            if (next == _active) return;
            _active = next;
            if (result != null && !string.IsNullOrWhiteSpace(result.SoundPath) && !token.IsCancellationRequested)
                play(result.SoundPath);
        }
    }

    private static bool SameRules(TelemetryDisplayRule[] left, TelemetryDisplayRule[] right) =>
        left.Length == right.Length && left.Zip(right).All(pair =>
            pair.First.MatchAny == pair.Second.MatchAny && pair.First.Text == pair.Second.Text &&
            pair.First.Accent == pair.Second.Accent && pair.First.SoundPath == pair.Second.SoundPath &&
            pair.First.PressAction == pair.Second.PressAction && pair.First.ImagePath == pair.Second.ImagePath &&
            pair.First.Blink == pair.Second.Blink &&
            SameSequence(pair.First.Sequence, pair.Second.Sequence) &&
            pair.First.Conditions.SequenceEqual(pair.Second.Conditions));

    private static bool SameSequence(TelemetryRuleSequence? left, TelemetryRuleSequence? right) =>
        left == null ? right == null : right != null && left.Valid == right.Valid && left.Steps.SequenceEqual(right.Steps);

    public void Dispose()
    {
        lock (_gate) _disposed = true;
    }
}
