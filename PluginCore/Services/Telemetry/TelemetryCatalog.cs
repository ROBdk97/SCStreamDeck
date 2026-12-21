using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ROBdk97.ScLocalTelemetry.Actions;
using ROBdk97.ScLocalTelemetry.Client;
using ROBdk97.ScLocalTelemetry.Fields;
using ROBdk97.ScLocalTelemetry.Models;

namespace SCStreamDeck.Services.Telemetry;

internal sealed record TelemetryOption(string Value, string Text, string Group)
{
    public TelemetryField? Field { get; init; }
}

internal static class TelemetryCatalog
{
    public static readonly TelemetryOption[] Toggles = GameToggles.Known
        .Select(toggle => new TelemetryOption(toggle.Id, toggle.Name, toggle.Category))
        .Concat(TelemetryFieldCatalog.Bundled.Fields.Where(field => field.Toggle != null && !field.Id.Contains("[]", StringComparison.Ordinal))
            .Select(field => new TelemetryOption("field:" + field.Id, field.Toggle!.Name, "Fields / " + field.Toggle.Category)
            {
                Field = field
            })).ToArray();

    private static readonly Dictionary<string, PropertyInfo[]> s_statPaths = DiscoverStatPaths();
    private static readonly ConditionalWeakTable<TelemetryFieldCatalog, TelemetryOption[]> s_options = new();
    public static readonly TelemetryOption[] Stats = GetStats(TelemetryFieldCatalog.Bundled);

    public static TelemetryOption[] GetStats(TelemetryFieldCatalog catalog) => s_options.GetValue(catalog, BuildStats);

    private static TelemetryOption[] BuildStats(TelemetryFieldCatalog catalog) => s_statPaths.Select(entry =>
        new TelemetryOption(entry.Key,
            string.Join(" / ", entry.Value.Skip(1).Select(property => Humanize(property.Name))),
            Humanize(entry.Value[0].Name)))
        .Concat(catalog.Fields.Concat(TelemetryFieldCatalog.Bundled.Fields)
            .DistinctBy(field => field.Id).Where(field => field.Id != "events")
            .Select(field => TelemetryFieldCatalog.Bundled.Find(field.Id) ?? field).Select(field =>
            new TelemetryOption("field:" + field.Id,
                string.Join(" / ", (field.Id.Contains('.') ? field.Id.Split('.').Skip(1) : [field.Id]).Select(part =>
                    CultureInfo.InvariantCulture.TextInfo.ToTitleCase(part.Replace('_', ' ').Replace("[]", "")))),
                "Fields / " + CultureInfo.InvariantCulture.TextInfo.ToTitleCase(field.Id.Split('.')[0]))
            {
                Field = field
            }))
        .ToArray();

    public static bool? GetToggle(string? key, TelemetrySnapshot snapshot) =>
        FindToggle(key)?.GetStateFromSections(snapshot.Vehicle, snapshot.Turret, snapshot.Weapons);

    public static string GetToggleStateLabel(string? key, bool? state)
    {
        if (state is not { } on || FindToggle(key) is not { } toggle)
        {
            return "--";
        }

        return on ? toggle.OnStateLabel : toggle.OffStateLabel;
    }

    public static Task<ActionResult>? SetToggle(ITelemetryClient client, string? key, bool value, CancellationToken token) =>
        FindToggle(key)?.SetAsync(client, value, token);

    public static TelemetryField? FindField(string? key) => key?.StartsWith("field:", StringComparison.Ordinal) == true
        ? TelemetryFieldCatalog.Bundled.Find(key["field:".Length..]) : null;

    private static TelemetryField? FindField(string? key, TelemetrySnapshot snapshot)
    {
        TelemetryField? known = FindField(key);
        TelemetryField? runtime = key?.StartsWith("field:", StringComparison.Ordinal) == true
            ? snapshot.Catalog.Find(key["field:".Length..]) : null;
        return known?.Kind == TelemetryFieldKind.Enum && runtime?.Kind == TelemetryFieldKind.Enum
            ? runtime : known ?? runtime;
    }

    internal static TelemetryDisplayRules DisplayRules(TelemetryField field, TelemetryFieldDisplayOptions? options) =>
        (options ?? TelemetryFieldDisplayOptions.Default).Apply(field,
            TelemetryFieldCatalog.Bundled.Find(field.Id) == null);

    public static GameToggle? FindToggle(string? key) => FindField(key)?.Toggle ??
        GameToggles.Known.FirstOrDefault(toggle => toggle.Id == key);

    public static string GetDisplayLabel(TelemetryOption option, bool toggle)
    {
        if (toggle)
        {
            return option.Text;
        }

        if (option.Field is { } field && field.Id.StartsWith("derived.", StringComparison.Ordinal))
        {
            return DisplayWords(field.Label);
        }

        string[] parts = option.Text.Split(" / ");
        string name = DisplayWords(parts[^1]);
        string? parentPart = GetDisplayParent(parts);
        string parent = DisplayWords(parentPart ?? option.Group.Split(" / ")[^1]);
        return name switch
        {
            "Current" or "Name" or "Display Name" or "Title" or "Text" or "Value" or "Label" or "Level" => parent,
            "Max" => $"{parent} Max",
            "Fraction" => $"{parent} Ratio",
            "Mode" or "Type" or "State" or "Status" or "Enabled" or "Active" =>
                parent.EndsWith(name, StringComparison.Ordinal) ? parent : $"{parent} {name}",
            "FPS" or "CPU" or "GPU" or "ID" when parentPart != null => $"{parent} {name}",
            "Uec Balance" => "aUEC",
            "X" or "Y" or "Z" => $"{parent} {name}",
            _ when name.EndsWith(" Name", StringComparison.Ordinal) => name[..^5],
            _ => name
        };
    }

    public static string GetDisplayContext(TelemetryOption option)
    {
        string root = DisplayWords(option.Group.Split(" / ")[^1]);
        string? parent = GetDisplayParent(option.Text.Split(" / "));
        parent = parent == null ? null : DisplayWords(parent);
        if (root == "Derived")
            return parent ?? "Telemetry";
        return parent == null || parent == root ? root : $"{root} / {parent}";
    }

    public static bool IsTextStat(string? key, TelemetrySnapshot? snapshot = null)
    {
        if ((snapshot == null ? FindField(key) : FindField(key, snapshot)) is { } field)
            return field.Kind is TelemetryFieldKind.Text or TelemetryFieldKind.Enum;
        if (key == null || !s_statPaths.TryGetValue(key, out PropertyInfo[]? path))
            return false;
        Type type = Nullable.GetUnderlyingType(path[^1].PropertyType) ?? path[^1].PropertyType;
        return type == typeof(string) || type.IsEnum;
    }

    private static bool IsDisplayContainer(string part) =>
        part is "State" or "Status" or "Settings" or "Details" or "Data" or "Debug" or "Instruments" or "Hierarchy";

    private static string? GetDisplayParent(string[] parts) =>
        parts.SkipLast(1).LastOrDefault(part => !IsDisplayContainer(part));

    private static string DisplayWords(string text)
    {
        if (text.StartsWith("Current ", StringComparison.Ordinal) || text.StartsWith("Tracked ", StringComparison.Ordinal))
            text = text[(text.IndexOf(' ') + 1)..];
        return Regex.Replace(text, @"\b(Fps|Cpu|Gpu|Rpm|Rtt|Id)\b", match => match.Value.ToUpperInvariant());
    }

    public static string GetStat(string? key, TelemetrySnapshot snapshot,
        TelemetryFieldDisplayOptions? options = null, TelemetryDisplaySurface surface = TelemetryDisplaySurface.Title)
    {
        if (key?.StartsWith("field:", StringComparison.Ordinal) == true)
        {
            string id = key["field:".Length..];
            TelemetryField? field = FindField(key, snapshot);
            object? reading = id.StartsWith("actor.state.tracked_contract.", StringComparison.Ordinal) &&
                              TelemetryFieldCatalog.Bundled.Find(id) != null
                ? ReadContract(id, snapshot.Actor?.State?.TrackedContract)
                : id.StartsWith("actor.state.tracked_contract.details.", StringComparison.Ordinal) &&
                  snapshot.Actor?.State?.TrackedContract is not { Revision: > 0, IsPending: false }
                    ? null
                : snapshot.Fields?.GetValueOrDefault(id);
            if (field != null && TelemetryFieldCatalog.Bundled.Find(id) == null)
                reading = FormatDynamicBytes(reading);
            return field?.Format(reading, surface, DisplayRules(field, options)) ?? "--";
        }
        if (key?.StartsWith("Actor.State.TrackedContract.Details.", StringComparison.Ordinal) == true &&
            snapshot.Actor?.State?.TrackedContract is { IsPending: true } or { Revision: 0 })
        {
            return "--";
        }
        if (key == null || !s_statPaths.TryGetValue(key, out PropertyInfo[]? path))
        {
            return "--";
        }

        object? value = snapshot;
        foreach (PropertyInfo property in path)
        {
            if (value == null)
            {
                return "--";
            }

            value = property.GetValue(value);
        }

        return value switch
        {
            null => "--",
            string text when string.IsNullOrWhiteSpace(text) => "--",
            float number when !float.IsFinite(number) => "--",
            float number when number != 0 && Math.Abs(number) < 0.01f =>
                number.ToString("G3", CultureInfo.CurrentCulture),
            float number => number.ToString("0.##", CultureInfo.CurrentCulture),
            sbyte or byte or short or ushort or int or uint or long or ulong =>
                ((IFormattable)value).ToString("N0", CultureInfo.CurrentCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.CurrentCulture) ?? "--",
            _ => value.ToString() ?? "--"
        };
    }

    public static TelemetrySeverity GetStatSeverity(string? key, TelemetrySnapshot snapshot, TelemetryFieldDisplayOptions options)
    {
        TelemetryField? field = FindField(key, snapshot);
        if (!options.WarningColors || field == null ||
            field.Kind is not (TelemetryFieldKind.Number or TelemetryFieldKind.Ratio or TelemetryFieldKind.Gauge or TelemetryFieldKind.Count))
            return TelemetrySeverity.Normal;
        object? reading = field.Id.StartsWith("actor.state.tracked_contract.", StringComparison.Ordinal) &&
                          TelemetryFieldCatalog.Bundled.Find(field.Id) != null
            ? ReadContract(field.Id, snapshot.Actor?.State?.TrackedContract)
            : field.Id.StartsWith("actor.state.tracked_contract.details.", StringComparison.Ordinal) &&
              snapshot.Actor?.State?.TrackedContract is not { Revision: > 0, IsPending: false }
                ? null
            : snapshot.Fields?.GetValueOrDefault(field.Id);
        return field.Evaluate(reading, DisplayRules(field, options));
    }

    public static double? GetStatFraction(string? key, TelemetrySnapshot snapshot)
    {
        object? value = null;
        TelemetryFieldKind? kind = null;
        if (key?.StartsWith("field:", StringComparison.Ordinal) == true)
        {
            string id = key["field:".Length..];
            value = snapshot.Fields?.GetValueOrDefault(id);
            kind = TelemetryFieldCatalog.Bundled.Find(id)?.Kind;
        }
        else if (key != null && s_statPaths.TryGetValue(key, out PropertyInfo[]? path) &&
                 path[^1].Name is nameof(Gauge.Fraction) or nameof(Gauge.Current))
        {
            value = snapshot;
            for (int i = 0; i < path.Length - 1 && value != null; i++)
                value = path[i].GetValue(value);
        }
        double? fraction = value switch
        {
            Gauge { Max: > 0 } gauge when float.IsFinite(gauge.Max) => gauge.Current / (double)gauge.Max,
            IConvertible number when kind == TelemetryFieldKind.Ratio => number.ToDouble(CultureInfo.InvariantCulture),
            _ => null
        };
        return fraction is { } result && double.IsFinite(result) ? Math.Clamp(result, 0, 1) : null;
    }

    private static object? ReadContract(string id, TrackedContractTelemetry? tracked)
    {
        if (id == "actor.state.tracked_contract.revision") return tracked?.Revision;
        ContractTelemetry? details = tracked is { Revision: > 0, IsPending: false } ? tracked.Details : null;
        return id switch
        {
            "actor.state.tracked_contract.details.contract_id" => details?.ContractId,
            "actor.state.tracked_contract.details.title" => details?.Title,
            "actor.state.tracked_contract.details.giver_name" => details?.GiverName,
            "actor.state.tracked_contract.details.current_objective.text" => details?.CurrentObjective,
            "actor.state.tracked_contract.details.objectives_completed" => details?.ObjectivesCompleted,
            "actor.state.tracked_contract.details.objectives_total" => details?.ObjectivesTotal,
            "actor.state.tracked_contract.details.ends_at_unix_ms" => details?.EndsAtUnixMilliseconds,
            _ => null
        };
    }

    private static object? FormatDynamicBytes(object? value) => value switch
    {
        byte[] bytes => Convert.ToHexString(bytes),
        IReadOnlyList<object?> values => values.Select(FormatDynamicBytes).ToArray(),
        _ => value
    };

    private static Dictionary<string, PropertyInfo[]> DiscoverStatPaths()
    {
        Dictionary<string, PropertyInfo[]> paths = new(StringComparer.Ordinal);
        Visit(typeof(TelemetrySnapshot), [], paths);
        return paths;
    }

    private static void Visit(Type type, PropertyInfo[] prefix, Dictionary<string, PropertyInfo[]> paths)
    {
        foreach (PropertyInfo property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            Type propertyType = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            PropertyInfo[] path = [.. prefix, property];
            if (propertyType.IsPrimitive || propertyType.IsEnum || propertyType == typeof(string))
            {
                paths.Add(string.Join(".", path.Select(part => part.Name)), path);
            }
            else if ((propertyType.Namespace == typeof(TelemetryFrame).Namespace || propertyType == typeof(ROBdk97.ScLocalTelemetry.Streaming.TelemetryLifeEvents)) &&
                     !propertyType.IsGenericType && !path.Take(path.Length - 1).Any(part =>
                         (Nullable.GetUnderlyingType(part.PropertyType) ?? part.PropertyType) == propertyType))
            {
                Visit(propertyType, path, paths);
            }
        }
    }

    private static string Humanize(string text) => Regex.Replace(text, "(?<=[a-z0-9])(?=[A-Z])", " ");
}
