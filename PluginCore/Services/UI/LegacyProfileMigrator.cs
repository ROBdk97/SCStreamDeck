using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace SCStreamDeck.Services.UI;

internal static partial class LegacyProfileMigrator
{
    private const string NewId = "com.robdk97.scstreamdeck";
    private static readonly UTF8Encoding s_utf8 = new(false, true);

    internal static string ProfilesPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "Elgato", "StreamDeck", "ProfilesV3");

    internal static string BackupsPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SCStreamDeck", "ProfileBackups");

    [GeneratedRegex("(\"UUID\"\\s*:\\s*\")com\\.jarex985\\.scstreamdeck(?=\"|\\.)", RegexOptions.CultureInvariant)]
    private static partial Regex LegacyUuidPattern();

    internal static ScanResult Scan(string profilesPath, IReadOnlyDictionary<string, string> catalog, bool updateControls = false)
    {
        ScanData data = FindChanges(profilesPath, catalog, updateControls);
        return new ScanResult(data.Profiles.Count, data.Converted, data.Skipped);
    }

    internal static MigrationResult Migrate(string profilesPath, string backupsPath, Func<bool> streamDeckIsRunning,
        IReadOnlyDictionary<string, string> catalog, MigrationProgress? progress = null, bool updateControls = false)
    {
        ArgumentNullException.ThrowIfNull(streamDeckIsRunning);
        EnsureStopped(streamDeckIsRunning);
        progress?.SetStage(MigrationStage.Scanning);
        ScanData data = FindChanges(profilesPath, catalog, updateControls);
        List<ProfileChanges> profiles = data.Profiles;
        if (profiles.Count == 0)
        {
            progress?.SetStage(MigrationStage.Completed);
            return new MigrationResult(0, null, data.Converted, data.Skipped, data.JarexReferences, data.SkipReasons, data.ProfileSummaries);
        }

        progress?.SetStage(MigrationStage.BackingUp);
        string backupPath = Path.Combine(backupsPath, $"migration-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(backupPath);
        foreach (ProfileChanges profile in profiles)
        {
            CopyDirectory(profile.Path, Path.Combine(backupPath, Path.GetFileName(profile.Path)));
        }

        List<ManifestChange> written = [];
        try
        {
            progress?.SetStage(MigrationStage.ApplyingChanges);
            foreach (ManifestChange change in profiles.SelectMany(profile => profile.Manifests))
            {
                EnsureStopped(streamDeckIsRunning);
                if (!File.ReadAllBytes(change.Path).AsSpan().SequenceEqual(change.Original))
                {
                    throw new IOException($"Profile changed during migration: {change.Path}");
                }

                WriteAtomically(change.Path, change.Updated);
                written.Add(change);
            }
        }
        catch (Exception ex)
        {
            bool running = streamDeckIsRunning();
            if (!running)
            {
                progress?.SetStage(MigrationStage.RollingBack);
                foreach (ManifestChange change in written.AsEnumerable().Reverse())
                {
                    try
                    {
                        EnsureStopped(streamDeckIsRunning);
                        if (!File.ReadAllBytes(change.Path).AsSpan().SequenceEqual(change.Updated))
                        {
                            throw new IOException($"Profile changed after conversion: {change.Path}");
                        }
                        WriteAtomically(change.Path, change.Original);
                    }
                    catch (Exception rollbackError)
                    {
                        progress?.SetStage(MigrationStage.RollbackFailed);
                        throw new IOException($"Migration failed and rollback was incomplete. Backup: {backupPath}",
                            new AggregateException(ex, rollbackError));
                    }
                }
                progress?.SetStage(MigrationStage.RolledBack);
            }
            else
            {
                progress?.SetStage(MigrationStage.RollbackSkippedStreamDeckRunning);
            }

            string status = running
                ? "Stream Deck restarted during conversion. Some profiles may be partially converted; close it and restore the backup."
                : "Changes made during this conversion were rolled back.";
            throw new IOException($"{status} Backup: {backupPath}", ex);
        }

        progress?.SetStage(MigrationStage.Completed);
        return new MigrationResult(profiles.Count, backupPath, data.Converted, data.Skipped, data.JarexReferences, data.SkipReasons, data.ProfileSummaries);
    }

    private static ScanData FindChanges(string profilesPath, IReadOnlyDictionary<string, string> catalog, bool updateControls)
    {
        List<ProfileChanges> result = [];
        int converted = 0;
        int skipped = 0;
        int jarexReferences = 0;
        Dictionary<LegacyManifestConverter.SkipReason, int> skipReasons = [];
        List<ProfileSummary> profileSummaries = [];
        if (!Directory.Exists(profilesPath))
        {
            return new ScanData(result, converted, skipped, jarexReferences, skipReasons, profileSummaries);
        }

        foreach (string profile in Directory.EnumerateDirectories(profilesPath, "*.sdProfile"))
        {
            List<ManifestChange> changes = [];
            string? profileName = null;
            int profileConverted = 0;
            int profileSkipped = 0;
            int profileJarexReferences = 0;
            Dictionary<LegacyManifestConverter.SkipReason, int> profileSkipReasons = [];
            Dictionary<LegacyManifestConverter.SkippedAction, int> profileSkippedActions = [];
            foreach (string manifest in EnumerateFiles(profile).Where(path =>
                         string.Equals(Path.GetFileName(path), "manifest.json", StringComparison.OrdinalIgnoreCase)))
            {
                byte[] original = File.ReadAllBytes(manifest);
                bool bom = original.AsSpan().StartsWith(Encoding.UTF8.Preamble);
                string text = s_utf8.GetString(original.AsSpan(bom ? Encoding.UTF8.Preamble.Length : 0));
                if (string.Equals(Path.GetDirectoryName(manifest), profile, StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        JObject root = JObject.Parse(text);
                        profileName = root["Name"]?.Type == JTokenType.String ? root.Value<string>("Name") : null;
                    }
                    catch (Newtonsoft.Json.JsonException)
                    {
                        // Profile names are optional diagnostics and must not affect migration.
                    }
                }
                int jarexMatches = updateControls ? 0 : LegacyUuidPattern().Count(text);
                bool hasJarex = jarexMatches > 0;
                bool hasMhwlng = !updateControls && text.Contains("com.mhwlng.starcitizen", StringComparison.Ordinal);
                bool hasControlUpdates = updateControls && LegacyManifestConverter.HasControlUpdates(text);
                if (!hasJarex && !hasMhwlng && !hasControlUpdates)
                {
                    continue;
                }

                _ = JToken.Parse(text);
                string updated = hasJarex
                    ? LegacyUuidPattern().Replace(text, match => match.Groups[1].Value + NewId)
                    : text;
                jarexReferences += jarexMatches;
                profileJarexReferences += jarexMatches;
                byte[] body = s_utf8.GetBytes(updated);
                byte[] bytes = bom ? [.. Encoding.UTF8.Preamble, .. body] : body;
                if (hasMhwlng || hasControlUpdates)
                {
                    LegacyManifestConverter.Conversion conversion = LegacyManifestConverter.Convert(bytes, catalog, updateControls);
                    bytes = conversion.Bytes;
                    converted += conversion.Converted;
                    skipped += conversion.Skipped;
                    profileConverted += conversion.Converted;
                    profileSkipped += conversion.Skipped;
                    foreach ((LegacyManifestConverter.SkipReason reason, int count) in conversion.SkipReasons)
                    {
                        skipReasons.TryGetValue(reason, out int previous);
                        skipReasons[reason] = previous + count;
                        profileSkipReasons.TryGetValue(reason, out int profilePrevious);
                        profileSkipReasons[reason] = profilePrevious + count;
                    }
                    foreach ((LegacyManifestConverter.SkippedAction detail, int count) in conversion.SkippedActions)
                    {
                        profileSkippedActions.TryGetValue(detail, out int previous);
                        profileSkippedActions[detail] = previous + count;
                    }
                }
                if (!original.AsSpan().SequenceEqual(bytes))
                {
                    changes.Add(new ManifestChange(manifest, original, bytes));
                }
            }

            if (changes.Count > 0)
            {
                result.Add(new ProfileChanges(profile, changes));
            }
            if (changes.Count > 0 || profileSkipped > 0)
            {
                profileSummaries.Add(new ProfileSummary(profileName, changes.Count > 0, profileConverted, profileSkipped,
                    profileJarexReferences, profileSkipReasons, profileSkippedActions));
            }
        }

        return new ScanData(result, converted, skipped, jarexReferences, skipReasons, profileSummaries);
    }

    private static IEnumerable<string> EnumerateFiles(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
        {
            throw new IOException($"Profile contains a link: {path}");
        }

        foreach (string file in Directory.EnumerateFiles(path))
        {
            if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            {
                throw new IOException($"Profile contains a link: {file}");
            }
            yield return file;
        }

        foreach (string directory in Directory.EnumerateDirectories(path))
        {
            foreach (string file in EnumerateFiles(directory))
            {
                yield return file;
            }
        }
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (string file in EnumerateFiles(source))
        {
            string target = Path.Combine(destination, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    private static void WriteAtomically(string path, byte[] bytes)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temporary, bytes);
            File.Move(temporary, path, true);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    private static void EnsureStopped(Func<bool> streamDeckIsRunning)
    {
        if (streamDeckIsRunning())
        {
            throw new InvalidOperationException("Stream Deck is running. Close it before migrating profiles.");
        }
    }

    internal sealed record ScanResult(int Profiles, int Converted, int Skipped);
    internal enum MigrationStage
    {
        Starting,
        Scanning,
        BackingUp,
        ApplyingChanges,
        RollingBack,
        RolledBack,
        RollbackFailed,
        RollbackSkippedStreamDeckRunning,
        Completed
    }

    internal sealed class MigrationProgress
    {
        internal MigrationStage Stage { get; private set; }
        internal void SetStage(MigrationStage stage) => Stage = stage;
    }

    internal sealed record MigrationResult(int Profiles, string? BackupPath, int Converted, int Skipped,
        int JarexReferences, IReadOnlyDictionary<LegacyManifestConverter.SkipReason, int> SkipReasons,
        IReadOnlyList<ProfileSummary> ProfileSummaries);
    internal sealed record ProfileSummary(string? Name, bool Changed, int Converted, int Skipped, int JarexReferences,
        IReadOnlyDictionary<LegacyManifestConverter.SkipReason, int> SkipReasons,
        IReadOnlyDictionary<LegacyManifestConverter.SkippedAction, int> SkippedActions);
    private sealed record ScanData(List<ProfileChanges> Profiles, int Converted, int Skipped,
        int JarexReferences, IReadOnlyDictionary<LegacyManifestConverter.SkipReason, int> SkipReasons,
        IReadOnlyList<ProfileSummary> ProfileSummaries);
    private sealed record ProfileChanges(string Path, List<ManifestChange> Manifests);
    private sealed record ManifestChange(string Path, byte[] Original, byte[] Updated);
}
