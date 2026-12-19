using Newtonsoft.Json.Linq;
using SCStreamDeck.Common;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Core;
using SCStreamDeck.Services.Data;
using SCStreamDeck.Services.Keybinding;
using System.Xml;
using System.Xml.Linq;

namespace SCStreamDeck.Services.UI;

internal static class LegacyActionCatalog
{
    // Both actions are Precision Targeting toggles; the function moved from Weapons to View.
    private static readonly IReadOnlyDictionary<string, string> s_confirmedMhwlngAliases =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["spaceship_weapons-v_weapon_ads_toggle"] = "spaceship_view-v_ads_toggle"
        };

    internal static IReadOnlyDictionary<string, string> Load(string cachePath, SCChannel channel)
    {
        Dictionary<string, string> result = new(StringComparer.OrdinalIgnoreCase);
        HashSet<string> ambiguous = new(StringComparer.OrdinalIgnoreCase);
        string file = Path.Combine(cachePath, channel.GetFolderName() + "-keybindings.json");
        if (!File.Exists(file))
        {
            return result;
        }

        {
            JObject root = JObject.Parse(File.ReadAllText(file));
            if (root["actions"] is not JArray actions)
            {
                throw new InvalidDataException($"Invalid action catalog: {file}");
            }

            foreach (JToken action in actions)
            {
                string? map = action.Value<string>("mapName");
                string? name = action.Value<string>("name");
                if (string.IsNullOrWhiteSpace(map) || string.IsNullOrWhiteSpace(name) ||
                    map.Contains('|', StringComparison.Ordinal) || name.Contains('|', StringComparison.Ordinal))
                {
                    continue;
                }

                string legacy = $"{map}-{name}";
                string current = $"v2|{name}|{map}";
                if (result.TryGetValue(legacy, out string? previous) &&
                    !string.Equals(previous, current, StringComparison.OrdinalIgnoreCase))
                {
                    result.Remove(legacy);
                    ambiguous.Add(legacy);
                }
                else if (!ambiguous.Contains(legacy))
                {
                    result[legacy] = current;
                }
            }
        }

        return result;
    }

    internal static IReadOnlyDictionary<string, string> LoadVerified(string cachePath, SCChannel channel)
    {
        string? installationKey = channel switch
        {
            SCChannel.Live => "liveInstallation",
            SCChannel.Hotfix => "hotfixInstallation",
            SCChannel.Ptu => "ptuInstallation",
            SCChannel.Eptu => "eptuInstallation",
            SCChannel.TechPreview => "techPreviewInstallation",
            _ => null
        };
        try
        {
            string statePath = Path.Combine(cachePath, ".plugin-state.json");
            string catalogPath = Path.Combine(cachePath, channel.GetFolderName() + "-keybindings.json");
            if (installationKey == null || !File.Exists(statePath) || !File.Exists(catalogPath))
            {
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }

            JObject state = JObject.Parse(File.ReadAllText(statePath));
            JObject catalog = JObject.Parse(File.ReadAllText(catalogPath));
            string? channelPath = state[installationKey]?.Value<string>("channelPath");
            string? sourcePath = catalog["metadata"]?.Value<string>("dataP4kPath");
            long? size = catalog["metadata"]?.Value<long?>("dataP4kSize");
            DateTime? lastWrite = catalog["metadata"]?.Value<DateTime?>("dataP4kLastWrite");
            if (string.IsNullOrWhiteSpace(channelPath) || string.IsNullOrWhiteSpace(sourcePath) ||
                !string.Equals(Path.GetFullPath(Path.Combine(channelPath, SCConstants.Files.DataP4KFileName)),
                    Path.GetFullPath(sourcePath), StringComparison.OrdinalIgnoreCase))
            {
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            FileInfo source = new(sourcePath);
            if (!source.Exists || size != source.Length || lastWrite?.ToUniversalTime() != source.LastWriteTimeUtc)
            {
                return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            return Load(cachePath, channel);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or Newtonsoft.Json.JsonException)
        {
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }
    }

    internal static async Task<IReadOnlyDictionary<string, string>> LoadVerifiedAsync(string cachePath, SCChannel channel)
    {
        IReadOnlyDictionary<string, string> catalog = LoadVerified(cachePath, channel);
        if (!s_confirmedMhwlngAliases.Any(alias =>
                !catalog.ContainsKey(alias.Key) && catalog.ContainsKey(alias.Value)))
        {
            return catalog;
        }

        try
        {
            string path = Path.Combine(cachePath, channel.GetFolderName() + "-keybindings.json");
            string? p4kPath = JObject.Parse(await File.ReadAllTextAsync(path).ConfigureAwait(false))
                ["metadata"]?.Value<string>("dataP4kPath");
            if (string.IsNullOrWhiteSpace(p4kPath))
            {
                return LoadVerified(cachePath, channel);
            }
            FileInfo before = new(p4kPath);
            long sizeBefore = before.Length;
            DateTime lastWriteBefore = before.LastWriteTimeUtc;

            SystemFileSystem files = new();
            using P4KArchiveService archive = new(files);
            if (!await archive.OpenArchiveAsync(p4kPath).ConfigureAwait(false))
            {
                return LoadVerified(cachePath, channel);
            }

            KeybindingProcessorService processor = new(
                archive, new CryXmlParserService(), new LocalizationService(archive, files),
                new KeybindingXmlParserService(), new KeybindingMetadataService(files),
                new KeybindingOutputService(files), files);
            CryXmlConversionResult profile = await processor.ReadDefaultProfileAsync().ConfigureAwait(false);
            if (!profile.IsSuccess || string.IsNullOrWhiteSpace(profile.Xml))
            {
                return LoadVerified(cachePath, channel);
            }

            IReadOnlyDictionary<string, string> verified = LoadVerified(cachePath, channel);
            string? verifiedPath = JObject.Parse(await File.ReadAllTextAsync(path).ConfigureAwait(false))
                ["metadata"]?.Value<string>("dataP4kPath");
            FileInfo after = new(p4kPath);
            if (verified.Count != catalog.Count || catalog.Any(pair =>
                    !verified.TryGetValue(pair.Key, out string? value) || value != pair.Value) ||
                string.IsNullOrWhiteSpace(verifiedPath) ||
                !string.Equals(Path.GetFullPath(verifiedPath), Path.GetFullPath(p4kPath), StringComparison.OrdinalIgnoreCase) ||
                !after.Exists || after.Length != sizeBefore || after.LastWriteTimeUtc != lastWriteBefore)
            {
                return verified;
            }
            return AddConfirmedAliases(verified, profile.Xml, s_confirmedMhwlngAliases);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
                                   Newtonsoft.Json.JsonException or XmlException)
        {
            return LoadVerified(cachePath, channel);
        }
    }

    internal static IReadOnlyDictionary<string, string> AddConfirmedAliases(
        IReadOnlyDictionary<string, string> catalog, string targetXml, IReadOnlyDictionary<string, string> aliases)
    {
        using StringReader text = new(targetXml);
        using XmlReader reader = XmlReader.Create(text, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        XDocument document = XDocument.Load(reader);
        Dictionary<string, int> targetCounts = new(StringComparer.OrdinalIgnoreCase);
        foreach (XElement map in document.Descendants().Where(element =>
                     string.Equals(element.Name.LocalName, "actionmap", StringComparison.OrdinalIgnoreCase)))
        {
            string? mapName = (string?)map.Attribute("name");
            foreach (XElement action in map.Descendants().Where(element =>
                         string.Equals(element.Name.LocalName, "action", StringComparison.OrdinalIgnoreCase) &&
                         element.Ancestors().FirstOrDefault(parent =>
                             string.Equals(parent.Name.LocalName, "actionmap", StringComparison.OrdinalIgnoreCase)) == map &&
                         !element.Ancestors().TakeWhile(parent => parent != map).Any(parent =>
                             string.Equals(parent.Name.LocalName, "action", StringComparison.OrdinalIgnoreCase))))
            {
                string? actionName = (string?)action.Attribute("name");
                if (!string.IsNullOrWhiteSpace(mapName) && !string.IsNullOrWhiteSpace(actionName))
                {
                    string key = $"{mapName}-{actionName}";
                    targetCounts.TryGetValue(key, out int count);
                    targetCounts[key] = count + 1;
                }
            }
        }

        Dictionary<string, string> result = new(catalog, StringComparer.OrdinalIgnoreCase);
        foreach ((string oldId, string newId) in aliases)
        {
            if (!result.ContainsKey(oldId) && !targetCounts.ContainsKey(oldId) &&
                targetCounts.TryGetValue(newId, out int count) && count == 1 &&
                catalog.TryGetValue(newId, out string? target))
            {
                result.Add(oldId, target);
            }
        }
        return result;
    }
}
