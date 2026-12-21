using System.Globalization;
using System.Security;
using System.Text;
using System.Text.Json;

namespace SCStreamDeck.Services.UI;

internal static class LegacyMigrationLog
{
    private const int MaxDetailsPerProfile = 100;
    internal static string PathName => Path.Combine(AppContext.BaseDirectory, "migration.log");

    internal static void WriteEvent(string path, string message)
    {
        try
        {
            string timestamp = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            File.AppendAllText(path, $"{timestamp} [LegacyMigration] {message}{Environment.NewLine}", Encoding.UTF8);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException or ArgumentException or NotSupportedException)
        {
            // Diagnostics must not interrupt profile conversion.
        }
    }

    internal static void WriteResult(string path, LegacyProfileMigrator.MigrationResult result, bool updateControls = false)
    {
        string convertedLabel = updateControls ? "profileActionsUpdated" : "mhwlngActionsConverted";
        StringBuilder message = new();
        _ = message.Append(CultureInfo.InvariantCulture,
            $"Completed: mode={(updateControls ? "profile-action-update" : "legacy-conversion")}, profiles={result.Profiles}, jarexUuidReferencesConverted={result.JarexReferences}, {convertedLabel}={result.Converted}, skipped={result.Skipped}");
        foreach ((LegacyManifestConverter.SkipReason reason, int count) in result.SkipReasons.OrderBy(item => item.Key))
        {
            _ = message.Append(CultureInfo.InvariantCulture, $"; {reason}={count}");
        }
        WriteEvent(path, message.ToString());
        foreach (LegacyProfileMigrator.ProfileSummary profile in result.ProfileSummaries)
        {
            string name = string.IsNullOrWhiteSpace(profile.Name) ? "(unnamed)" : profile.Name;
            if (name.Length > 256)
            {
                name = name[..256] + "...";
            }
            StringBuilder details = new();
            _ = details.Append(CultureInfo.InvariantCulture,
                $"Profile name={JsonSerializer.Serialize(name)}; changed={profile.Changed}; jarexUuidReferencesConverted={profile.JarexReferences}; {convertedLabel}={profile.Converted}; skipped={profile.Skipped}");
            foreach ((LegacyManifestConverter.SkipReason reason, int count) in profile.SkipReasons.OrderBy(item => item.Key))
            {
                _ = details.Append(CultureInfo.InvariantCulture, $"; {reason}={count}");
            }
            WriteEvent(path, details.ToString());
            foreach ((LegacyManifestConverter.SkippedAction detail, int count) in profile.SkippedActions
                         .OrderBy(item => item.Key.Reason)
                         .ThenBy(item => item.Key.ActionType, StringComparer.Ordinal)
                         .ThenBy(item => item.Key.FunctionId, StringComparer.Ordinal)
                         .Take(MaxDetailsPerProfile))
            {
                WriteEvent(path, FormattableString.Invariant(
                    $"Skipped profile={JsonSerializer.Serialize(name)}; reason={detail.Reason}; action={detail.ActionType}; function={JsonSerializer.Serialize(detail.FunctionId)}; count={count}"));
            }
            if (profile.SkippedActions.Count > MaxDetailsPerProfile)
            {
                int omitted = profile.SkippedActions.Count - MaxDetailsPerProfile;
                WriteEvent(path, FormattableString.Invariant(
                    $"Skipped profile={JsonSerializer.Serialize(name)}; additionalDistinctDetailsOmitted={omitted}"));
            }
        }
    }
}
