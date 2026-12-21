using System.Text;
using System.Text.Json;

namespace SCStreamDeck.Services.UI;

internal static class LegacyManifestConverter
{
    private const string OldPlugin = "com.mhwlng.starcitizen";
    private const string NewPlugin = "com.robdk97.scstreamdeck";
    private const string OldStatic = OldPlugin + ".static";
    private const string OldDial = OldPlugin + ".dial";
    private const string NewAdaptive = NewPlugin + ".adaptivekey";
    private const string TelemetryStat = NewPlugin + ".telemetrystat";
    private const string TelemetryAction = NewPlugin + ".telemetryaction";
    private const string TelemetryToggle = NewPlugin + ".telemetrytoggle";
    private const string TelemetryDial = NewPlugin + ".telemetrydial";
    private const string NewToggle = NewPlugin + ".togglekey";
    private const string NewDial = NewPlugin + ".adaptivedial";
    private static readonly IReadOnlyDictionary<string, ControlActionUpdater> s_controlActionUpdates =
        new Dictionary<string, ControlActionUpdater>(StringComparer.Ordinal)
        {
            [TelemetryStat] = ConvertTelemetryStat,
            [TelemetryAction] = ConvertTelemetryAction,
            [TelemetryToggle] = ConvertTelemetryToggle,
            [TelemetryDial] = ConvertTelemetryDial
        };

    internal static Conversion Convert(byte[] original, IReadOnlyDictionary<string, string> catalog, bool updateControls = false)
    {
        int bomLength = original.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
        ReadOnlySpan<byte> json = original.AsSpan(bomLength);
        Utf8JsonReader reader = new(json);
        List<ObjectNode> objects = [];
        if (!reader.Read())
        {
            throw new JsonException("Empty manifest.");
        }
        _ = ReadValue(ref reader, objects);
        if (reader.Read())
        {
            throw new JsonException("Unexpected content after manifest.");
        }

        List<Edit> edits = [];
        int skipped = 0;
        Dictionary<SkipReason, int> skipReasons = [];
        Dictionary<SkippedAction, int> skippedActions = [];
        int converted = 0;
        void Skip(SkipReason reason, ObjectNode action, string uuid)
        {
            skipped++;
            skipReasons.TryGetValue(reason, out int count);
            skipReasons[reason] = count + 1;
            string actionType = uuid switch
            {
                OldStatic => "static",
                OldPlugin + ".macro" => "macro",
                OldPlugin + ".dial" => "dial",
                TelemetryStat => "telemetry-stat",
                TelemetryAction => "telemetry-action",
                TelemetryToggle => "telemetry-toggle",
                TelemetryDial => "telemetry-dial",
                _ => "other"
            };
            string? function = action.Properties.TryGetValue("Settings", out Node? node) && node is ObjectNode actionSettings &&
                               actionSettings.Properties.TryGetValue("function", out Node? functionNode) && functionNode is StringNode value
                ? value.Value
                : null;
            string functionId = string.IsNullOrWhiteSpace(function) ? "(not set)" :
                IsSafeFunctionId(function) ? function : "(redacted)";
            SkippedAction detail = new(reason, actionType, functionId);
            skippedActions.TryGetValue(detail, out int occurrences);
            skippedActions[detail] = occurrences + 1;
        }

        foreach (ObjectNode action in objects)
        {
            if (!action.Properties.TryGetValue("UUID", out Node? uuidNode) || uuidNode is not StringNode uuid)
            {
                continue;
            }

            if (updateControls)
            {
                if (s_controlActionUpdates.TryGetValue(uuid.Value, out ControlActionUpdater? update) &&
                    update(action, uuid, edits, Skip))
                {
                    converted++;
                }
                continue;
            }

            if (!uuid.Value.StartsWith(OldPlugin + ".", StringComparison.Ordinal)) continue;
            if (uuid.Value == OldDial)
            {
                if (ConvertMhwlngDial(action, uuid, catalog, edits, Skip)) converted++;
                continue;
            }
            if (uuid.Value != OldStatic)
            {
                Skip(SkipReason.UnsupportedAction, action, uuid.Value);
                continue;
            }
            if (!action.Properties.TryGetValue("Settings", out Node? settingsNode) || settingsNode is not ObjectNode settings)
            {
                Skip(SkipReason.MissingSettings, action, uuid.Value);
                continue;
            }
            if (!settings.Properties.TryGetValue("function", out Node? functionNode) || functionNode is not StringNode function)
            {
                Skip(SkipReason.MissingFunction, action, uuid.Value);
                continue;
            }
            if (!catalog.TryGetValue(function.Value, out string? target))
            {
                Skip(string.IsNullOrWhiteSpace(function.Value) ? SkipReason.MissingFunction : SkipReason.UnavailableFunction,
                    action, uuid.Value);
                continue;
            }
            if (settings.Properties.Keys.Any(key => key is not ("function" or "clickSound" or "clickSoundPath")))
            {
                Skip(SkipReason.UnsupportedSettings, action, uuid.Value);
                continue;
            }
            if (action.Properties.TryGetValue("Plugin", out Node? owner) && owner != null &&
                (owner is not ObjectNode ownerObject ||
                 !ownerObject.Properties.TryGetValue("UUID", out Node? ownerUuid) ||
                 ownerUuid is not StringNode { Value: OldPlugin }))
            {
                Skip(SkipReason.PluginMismatch, action, uuid.Value);
                continue;
            }

            settings.Properties.TryGetValue("clickSound", out Node? soundNode);
            bool hasExistingSound = settings.Properties.TryGetValue("clickSoundPath", out Node? existingSoundNode);
            string soundValue = (soundNode as StringNode)?.Value ?? string.Empty;
            if ((soundNode != null && soundNode is not StringNode) ||
                (hasExistingSound && (existingSoundNode is StringNode existingSound
                    ? !string.Equals(existingSound.Value, soundValue, StringComparison.Ordinal)
                    : existingSoundNode != null || soundValue.Length > 0)))
            {
                Skip(SkipReason.ConflictingSound, action, uuid.Value);
                continue;
            }

            edits.Add(Replace(uuid, NewAdaptive));
            edits.Add(Replace(function, target));
            if (action.Properties.TryGetValue("Name", out Node? nameNode) &&
                nameNode is StringNode { Value: "Static Button" } name)
            {
                edits.Add(Replace(name, "Adaptive Key"));
            }
            if (action.Properties.TryGetValue("Plugin", out Node? pluginNode) && pluginNode is ObjectNode plugin &&
                plugin.Properties.TryGetValue("UUID", out Node? pluginUuidNode) &&
                pluginUuidNode is StringNode pluginUuid && pluginUuid.Value == OldPlugin)
            {
                edits.Add(Replace(pluginUuid, NewPlugin));
                if (plugin.Properties.TryGetValue("Name", out Node? pluginNameNode) &&
                    pluginNameNode is StringNode { Value: "Star Citizen" } pluginName)
                {
                    edits.Add(Replace(pluginName, "Star Citizen Stream Deck"));
                }
            }

            if (soundNode is StringNode { Value.Length: > 0 } clickSound && !hasExistingSound)
            {
                byte[] prefix = Encoding.UTF8.GetBytes(",\"clickSoundPath\":");
                byte[] value = JsonSerializer.SerializeToUtf8Bytes(clickSound.Value);
                edits.Add(new Edit(settings.End, 0, [.. prefix, .. value]));
            }
            converted++;
        }

        if (edits.Count == 0)
        {
            return new Conversion(original, converted, skipped, skipReasons, skippedActions);
        }

        using MemoryStream output = new();
        if (bomLength > 0)
        {
            output.Write(original.AsSpan(0, bomLength));
        }
        int position = 0;
        foreach (Edit edit in edits.OrderBy(edit => edit.Start))
        {
            output.Write(json[position..edit.Start]);
            output.Write(edit.Replacement);
            position = edit.Start + edit.Length;
        }
        output.Write(json[position..]);
        return new Conversion(output.ToArray(), converted, skipped, skipReasons, skippedActions);
    }

    internal static bool HasControlUpdates(string manifest) =>
        s_controlActionUpdates.Keys.Any(uuid => manifest.Contains(uuid, StringComparison.Ordinal));

    private static bool ConvertMhwlngDial(ObjectNode action, StringNode uuid, IReadOnlyDictionary<string, string> catalog,
        List<Edit> edits, Action<SkipReason, ObjectNode, string> skip)
    {
        if (!action.Properties.TryGetValue("Settings", out Node? node) || node is not ObjectNode settings)
        {
            skip(SkipReason.MissingSettings, action, uuid.Value);
            return false;
        }
        string[] fields = ["functioncw", "functionccw", "functionpress", "functiontouchpress", "functiontouchlongpress", "delay"];
        if (settings.Properties.Any(pair => !fields.Contains(pair.Key, StringComparer.Ordinal) ||
            pair.Value is not (null or StringNode)))
        {
            skip(SkipReason.UnsupportedSettings, action, uuid.Value);
            return false;
        }
        if (action.Properties.TryGetValue("Plugin", out Node? owner) && owner != null &&
            (owner is not ObjectNode ownerObject ||
             !ownerObject.Properties.TryGetValue("UUID", out Node? ownerUuid) ||
             ownerUuid is not StringNode { Value: OldPlugin }))
        {
            skip(SkipReason.PluginMismatch, action, uuid.Value);
            return false;
        }

        string Value(string key) => (settings.Properties.GetValueOrDefault(key) as StringNode)?.Value ?? "";
        string delay = Value("delay");
        if (!string.IsNullOrWhiteSpace(Value("functiontouchlongpress")) ||
            (!string.IsNullOrWhiteSpace(delay) && delay != "40"))
        {
            skip(SkipReason.UnsupportedSettings, action, uuid.Value);
            return false;
        }
        string[] source = [Value("functionccw"), Value("functioncw"), Value("functionpress"), Value("functiontouchpress")];
        if (source.All(string.IsNullOrWhiteSpace))
        {
            skip(SkipReason.MissingFunction, action, uuid.Value);
            return false;
        }
        if (string.IsNullOrWhiteSpace(source[3]) && source.Take(3).Any(value => !string.IsNullOrWhiteSpace(value)))
        {
            skip(SkipReason.UnsupportedSettings, action, uuid.Value);
            return false;
        }
        string?[] mapped = new string?[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(source[i])) continue;
            if (!catalog.TryGetValue(source[i], out string? target))
            {
                skip(SkipReason.UnavailableFunction, action, uuid.Value);
                return false;
            }
            mapped[i] = target;
        }
        edits.Add(Replace(uuid, NewDial));
        if (action.Properties.TryGetValue("Name", out Node? nameNode) && nameNode is StringNode { Value: "Dial Button" } name)
            edits.Add(Replace(name, "Adaptive Dial"));
        if (owner is ObjectNode plugin && plugin.Properties.TryGetValue("UUID", out Node? pluginUuidNode) &&
            pluginUuidNode is StringNode pluginUuid)
        {
            edits.Add(Replace(pluginUuid, NewPlugin));
            if (plugin.Properties.TryGetValue("Name", out Node? pluginNameNode) &&
                pluginNameNode is StringNode { Value: "Star Citizen" } pluginName)
                edits.Add(Replace(pluginName, "Star Citizen Stream Deck"));
        }
        string prefix = settings.Properties.Count == 0 ? "" : ",";
        string extra = JsonSerializer.Serialize(new
        {
            rotateLeftFunction = mapped[0],
            rotateRightFunction = mapped[1],
            pressFunction = mapped[2],
            touchFunctionsEnabled = true,
            touchLeftFunction = mapped[3],
            touchMiddleFunction = mapped[3],
            touchRightFunction = mapped[3]
        });
        edits.Add(new Edit(settings.End, 0, Encoding.UTF8.GetBytes(prefix + extra[1..^1])));
        return true;
    }

    private static bool ConvertTelemetryStat(ObjectNode action, StringNode uuid, List<Edit> edits,
        Action<SkipReason, ObjectNode, string> skip) =>
        ConvertTelemetryControl(action, uuid, edits, skip, isStat: true);

    private static bool ConvertTelemetryAction(ObjectNode action, StringNode uuid, List<Edit> edits,
        Action<SkipReason, ObjectNode, string> skip) =>
        ConvertTelemetryControl(action, uuid, edits, skip, isStat: false);

    private static bool ConvertTelemetryToggle(ObjectNode action, StringNode uuid, List<Edit> edits,
        Action<SkipReason, ObjectNode, string> skip)
    {
        if (!action.Properties.TryGetValue("Settings", out Node? node) || node is not ObjectNode settings)
        {
            skip(SkipReason.MissingSettings, action, uuid.Value);
            return false;
        }
        if (settings.Properties.Keys.Any(key => key is not ("selection" or "showLabel" or "showValue" or "instrumentStyle")) ||
            !settings.Properties.TryGetValue("selection", out Node? selection) ||
            selection is not StringNode selected || string.IsNullOrWhiteSpace(selected.Value) ||
            settings.Properties.Any(pair => pair.Key is "showLabel" or "showValue" or "instrumentStyle" &&
                pair.Value is not ScalarNode { Type: JsonTokenType.True or JsonTokenType.False }))
        {
            skip(SkipReason.UnsupportedSettings, action, uuid.Value);
            return false;
        }
        if (action.Properties.TryGetValue("Plugin", out Node? owner) && owner != null &&
            (owner is not ObjectNode ownerObject ||
             !ownerObject.Properties.TryGetValue("UUID", out Node? ownerUuid) ||
             ownerUuid is not StringNode { Value: NewPlugin }))
        {
            skip(SkipReason.PluginMismatch, action, uuid.Value);
            return false;
        }

        edits.Add(Replace(uuid, NewToggle));
        if (action.Properties.TryGetValue("Name", out Node? nameNode) &&
            nameNode is StringNode { Value: "Telemetry Toggle" } name)
            edits.Add(Replace(name, "Toggle Key"));
        string extra = ",\"directTelemetryToggle\":true,\"telemetrySelection\":" +
            JsonSerializer.Serialize(selected.Value) +
            (settings.Properties.ContainsKey("instrumentStyle") ? "" : ",\"instrumentStyle\":true");
        edits.Add(new Edit(settings.End, 0, Encoding.UTF8.GetBytes(extra)));
        return true;
    }

    private static bool ConvertTelemetryDial(ObjectNode action, StringNode uuid, List<Edit> edits,
        Action<SkipReason, ObjectNode, string> skip)
    {
        if (!action.Properties.TryGetValue("Settings", out Node? node) || node is not ObjectNode settings)
        {
            skip(SkipReason.MissingSettings, action, uuid.Value);
            return false;
        }
        bool invalid = settings.Properties.Keys.Any(key => key is not ("selection" or "pages" or "allowActions" or
                "fieldDisplay" or "showLabel" or "showValue" or "instrumentStyle" or "compactDisplay")) ||
            settings.Properties.Any(pair => pair.Key switch
            {
                "selection" => pair.Value is not StringNode,
                "pages" => pair.Value is not ScalarNode { Type: JsonTokenType.StartArray },
                "fieldDisplay" => pair.Value is not ObjectNode,
                "allowActions" or "showLabel" or "showValue" or "instrumentStyle" or "compactDisplay" =>
                    pair.Value is not ScalarNode { Type: JsonTokenType.True or JsonTokenType.False },
                _ => false
            });
        if (invalid)
        {
            skip(SkipReason.UnsupportedSettings, action, uuid.Value);
            return false;
        }
        if (action.Properties.TryGetValue("Plugin", out Node? owner) && owner != null &&
            (owner is not ObjectNode ownerObject ||
             !ownerObject.Properties.TryGetValue("UUID", out Node? ownerUuid) ||
             ownerUuid is not StringNode { Value: NewPlugin }))
        {
            skip(SkipReason.PluginMismatch, action, uuid.Value);
            return false;
        }

        edits.Add(Replace(uuid, NewDial));
        if (action.Properties.TryGetValue("Name", out Node? nameNode) &&
            nameNode is StringNode { Value: "Telemetry Dial" } name)
            edits.Add(Replace(name, "Adaptive Dial"));
        string prefix = settings.Properties.Count == 0 ? "" : ",";
        edits.Add(new Edit(settings.End, 0, Encoding.UTF8.GetBytes(prefix + "\"telemetryDialMode\":true")));
        return true;
    }

    private static bool ConvertTelemetryControl(ObjectNode action, StringNode uuid, List<Edit> edits,
        Action<SkipReason, ObjectNode, string> skip, bool isStat)
    {
        if (!action.Properties.TryGetValue("Settings", out Node? statNode) || statNode is not ObjectNode stat)
        {
            skip(SkipReason.MissingSettings, action, uuid.Value);
            return false;
        }

        bool unsupported = isStat
            ? stat.Properties.Keys.Any(key => key is not ("selection" or "showLabel" or "showValue" or
                    "instrumentStyle" or "compactDisplay" or "fieldDisplay")) ||
              (stat.Properties.TryGetValue("instrumentStyle", out Node? style) &&
               style is not ScalarNode { Type: JsonTokenType.True or JsonTokenType.False })
            : stat.Properties.Keys.Any(key => key is not ("selection" or "showLabel")) ||
              !stat.Properties.TryGetValue("selection", out Node? selection) ||
              selection is not StringNode selectedAction || string.IsNullOrWhiteSpace(selectedAction.Value) ||
              (stat.Properties.TryGetValue("showLabel", out Node? label) &&
               label is not ScalarNode { Type: JsonTokenType.True or JsonTokenType.False });
        if (unsupported)
        {
            skip(SkipReason.UnsupportedSettings, action, uuid.Value);
            return false;
        }
        if (action.Properties.TryGetValue("Plugin", out Node? statOwner) && statOwner != null &&
            (statOwner is not ObjectNode statOwnerObject ||
             !statOwnerObject.Properties.TryGetValue("UUID", out Node? statOwnerUuid) ||
             statOwnerUuid is not StringNode { Value: NewPlugin }))
        {
            skip(SkipReason.PluginMismatch, action, uuid.Value);
            return false;
        }

        edits.Add(Replace(uuid, NewAdaptive));
        if (action.Properties.TryGetValue("Name", out Node? statNameNode) &&
            statNameNode is StringNode { Value: "Telemetry Stat" or "Telemetry Action" } statName)
        {
            edits.Add(Replace(statName, "Adaptive Key"));
        }

        string prefix = stat.Properties.Count == 0 ? "" : ",";
        string extra;
        if (isStat)
        {
            string instrument = stat.Properties.ContainsKey("instrumentStyle") ? "" : ",\"instrumentStyle\":true";
            extra = "\"telemetryDisplayEnabled\":true" + instrument;
        }
        else
        {
            StringNode selected = (StringNode)stat.Properties["selection"]!;
            string labelValue = stat.Properties.TryGetValue("showLabel", out Node? node) &&
                           node is ScalarNode { Type: JsonTokenType.False } ? "false" : "true";
            extra = "\"directTelemetryAction\":" + JsonSerializer.Serialize(selected.Value) +
                    ",\"directTelemetryShowLabel\":" + labelValue;
        }
        edits.Add(new Edit(stat.End, 0, Encoding.UTF8.GetBytes(prefix + extra)));
        return true;
    }

    private static bool IsSafeFunctionId(string value) =>
        value.Length <= 160 && value.Contains('-', StringComparison.Ordinal) &&
        value.All(character => char.IsAsciiLetterOrDigit(character) || character is '_' or '-');

    private static Edit Replace(StringNode node, string value) =>
        new(node.Start, node.Length, JsonSerializer.SerializeToUtf8Bytes(value));

    private static Node? ReadValue(ref Utf8JsonReader reader, List<ObjectNode> objects)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.StartObject:
                ObjectNode obj = new();
                objects.Add(obj);
                while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                {
                    if (reader.TokenType != JsonTokenType.PropertyName)
                    {
                        throw new JsonException("Expected a property.");
                    }
                    string name = reader.GetString()!;
                    if (!reader.Read())
                    {
                        throw new JsonException("Missing property value.");
                    }
                    Node? value = ReadValue(ref reader, objects);
                    if (!obj.Properties.TryAdd(name, value))
                    {
                        throw new JsonException($"Duplicate property: {name}");
                    }
                }
                if (reader.TokenType != JsonTokenType.EndObject)
                {
                    throw new JsonException("Unclosed object.");
                }
                obj.End = checked((int)reader.TokenStartIndex);
                return obj;
            case JsonTokenType.StartArray:
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    _ = ReadValue(ref reader, objects);
                }
                if (reader.TokenType != JsonTokenType.EndArray)
                {
                    throw new JsonException("Unclosed array.");
                }
                return new ScalarNode(JsonTokenType.StartArray);
            case JsonTokenType.String:
                int start = checked((int)reader.TokenStartIndex);
                return new StringNode(reader.GetString()!, start, checked((int)reader.BytesConsumed) - start);
            case JsonTokenType.Null:
                return null;
            default:
                return new ScalarNode(reader.TokenType);
        }
    }

    internal enum SkipReason
    {
        UnsupportedAction,
        MissingSettings,
        MissingFunction,
        UnavailableFunction,
        UnsupportedSettings,
        PluginMismatch,
        ConflictingSound
    }

    internal sealed record SkippedAction(SkipReason Reason, string ActionType, string FunctionId);
    internal sealed record Conversion(byte[] Bytes, int Converted, int Skipped, IReadOnlyDictionary<SkipReason, int> SkipReasons,
        IReadOnlyDictionary<SkippedAction, int> SkippedActions);
    private abstract record Node;
    private sealed record ScalarNode(JsonTokenType Type) : Node;
    private sealed record ObjectNode : Node
    {
        internal Dictionary<string, Node?> Properties { get; } = new(StringComparer.Ordinal);
        internal int End { get; set; }
    }
    private sealed record StringNode(string Value, int Start, int Length) : Node;
    private sealed record Edit(int Start, int Length, byte[] Replacement);
    private delegate bool ControlActionUpdater(ObjectNode action, StringNode uuid, List<Edit> edits,
        Action<SkipReason, ObjectNode, string> skip);
}
