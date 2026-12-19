using System.Text;
using System.Text.Json;

namespace SCStreamDeck.Services.UI;

internal static class LegacyManifestConverter
{
    private const string OldPlugin = "com.mhwlng.starcitizen";
    private const string NewPlugin = "com.robdk97.scstreamdeck";
    private const string OldStatic = OldPlugin + ".static";
    private const string NewAdaptive = NewPlugin + ".adaptivekey";

    internal static Conversion Convert(byte[] original, IReadOnlyDictionary<string, string> catalog)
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
            if (!action.Properties.TryGetValue("UUID", out Node? uuidNode) || uuidNode is not StringNode uuid ||
                !uuid.Value.StartsWith(OldPlugin + ".", StringComparison.Ordinal))
            {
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
                return new ScalarNode();
            case JsonTokenType.String:
                int start = checked((int)reader.TokenStartIndex);
                return new StringNode(reader.GetString()!, start, checked((int)reader.BytesConsumed) - start);
            case JsonTokenType.Null:
                return null;
            default:
                return new ScalarNode();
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
    private sealed record ScalarNode : Node;
    private sealed record ObjectNode : Node
    {
        internal Dictionary<string, Node?> Properties { get; } = new(StringComparer.Ordinal);
        internal int End { get; set; }
    }
    private sealed record StringNode(string Value, int Start, int Length) : Node;
    private sealed record Edit(int Start, int Length, byte[] Replacement);
}
