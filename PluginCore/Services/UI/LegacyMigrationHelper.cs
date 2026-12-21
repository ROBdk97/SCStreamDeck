using System.Diagnostics;
using System.Runtime.InteropServices;
using Newtonsoft.Json.Linq;
using SCStreamDeck.Models;

namespace SCStreamDeck.Services.UI;

internal static partial class LegacyMigrationHelper
{
    internal const string Argument = "--migrate-legacy-profiles";
    internal const string ControlUpdateArgument = "--update-profile-actions";
    internal const string TelemetryStatsArgument = "--migrate-telemetry-stats";
    private const uint OkCancel = 0x00000001;
    private const uint YesNo = 0x00000004;
    private const uint IconError = 0x00000010;
    private const uint IconInformation = 0x00000040;
    private const int Ok = 1;
    private const int Yes = 6;

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int MessageBox(nint window, string text, string caption, uint type);

    internal static void Start(string locale, string executable, SCChannel channel, bool updateControls = false)
    {
        string normalizedLocale = locale is "de" or "fr" or "es" ? locale : "en";
        string eventName = @"Local\SCStreamDeck.MigrationReady." + Guid.NewGuid().ToString("N");
        using EventWaitHandle ready = new(false, EventResetMode.AutoReset, eventName);
        Type shellType = Type.GetTypeFromProgID("Shell.Application")
            ?? throw new InvalidOperationException("The Windows desktop shell is unavailable.");
        dynamic shell = Activator.CreateInstance(shellType)
            ?? throw new InvalidOperationException("The Windows desktop shell could not be opened.");
        dynamic windows = shell.Windows();
        object location = 0;
        object root = 0;
        int windowHandle = 0;
        dynamic desktop = windows.FindWindowSW(ref location, ref root, 8, out windowHandle, 1);
        if (desktop == null)
        {
            throw new InvalidOperationException("The Windows desktop is unavailable.");
        }

        string argument = updateControls ? ControlUpdateArgument : Argument;
        desktop.Document.Application.ShellExecute(executable, $"{argument} {normalizedLocale} {eventName} {channel}",
            Path.GetDirectoryName(executable), "open", 1);
        if (!ready.WaitOne(TimeSpan.FromSeconds(15)))
        {
            throw new InvalidOperationException("The migration helper did not start.");
        }
    }

    internal static async Task RunAsync(string locale, string eventName, SCChannel channel, bool updateControls = false)
    {
        if (!EventWaitHandle.TryOpenExisting(eventName, out EventWaitHandle? ready))
        {
            return;
        }
        using (ready)
        {
            ready.Set();
        }
        JObject messages = LoadMessages(locale);
        string title = updateControls
            ? Text(messages, "StatHelperTitle", "Update profile actions")
            : Text(messages, "HelperTitle", "Legacy profile conversion");
        using Semaphore gate = new(1, 1, @"Local\SCStreamDeck.LegacyProfileMigration.Gate");
        if (!gate.WaitOne(0))
        {
            _ = MessageBox(0, Text(messages, "AlreadyRunning", "A profile conversion is already running."), title, IconInformation);
            return;
        }

        string logPath = LegacyMigrationLog.PathName;
        string stage = "waiting for Stream Deck";
        LegacyProfileMigrator.MigrationProgress progress = new();
        LegacyMigrationLog.WriteEvent(logPath, $"Started; mode={(updateControls ? "profile-action-update" : "legacy-conversion")}; waiting for Stream Deck to close.");
        try
        {
            string? streamDeckPath = FindStreamDeckPath();
            if (!WaitForStreamDeckExit(
                    () => MessageBox(0, Text(messages, "ClosePrompt",
                            "Quit Stream Deck completely, including its tray icon, then select OK. Do not reopen it until conversion finishes."),
                        title, OkCancel | IconInformation) == Ok,
                    StreamDeckIsRunning))
            {
                LegacyMigrationLog.WriteEvent(logPath, "Cancelled before conversion.");
                return;
            }

            stage = "loading action catalog";
            IReadOnlyDictionary<string, string> catalog = updateControls
                ? new Dictionary<string, string>()
                : await LegacyActionCatalog.LoadVerifiedAsync(
                    Path.Combine(AppContext.BaseDirectory, "cache"), channel).ConfigureAwait(false);
            using Mutex mutex = new(true, @"Local\SCStreamDeck.LegacyProfileMigration", out bool ownsMutex);
            if (!ownsMutex)
            {
                _ = MessageBox(0, Text(messages, "AlreadyRunning", "A profile conversion is already running."), title, IconInformation);
                return;
            }
            try
            {
                stage = "converting profiles";
                LegacyMigrationLog.WriteEvent(logPath, "Stream Deck closed; starting conversion.");
                LegacyProfileMigrator.MigrationResult result = LegacyProfileMigrator.Migrate(
                    LegacyProfileMigrator.ProfilesPath, LegacyProfileMigrator.BackupsPath, StreamDeckIsRunning, catalog, progress,
                    updateControls);
                LegacyMigrationLog.WriteResult(logPath, result, updateControls);

                stage = "showing result";
                string summary = result.Profiles == 0
                    ? updateControls ? Text(messages, "StatNothingFound", "No supported profile actions to update were found.")
                        : Text(messages, "NothingFound", "No legacy profiles were found.")
                    : Text(messages, "Completed", "Converted {count} profiles.\n\nBackup: {path}")
                        .Replace("{count}", result.Profiles.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
                        .Replace("{path}", result.BackupPath, StringComparison.Ordinal);
                if (result.Skipped > 0)
                {
                    summary += "\n\n" + Text(messages, "Skipped",
                            "{count} unsupported, unconfigured or unavailable actions were left unchanged.")
                        .Replace("{count}", result.Skipped.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
                }
                if (streamDeckPath != null)
                {
                    summary += "\n\n" + Text(messages, "Reopen", "Reopen Stream Deck now?");
                    if (MessageBox(0, summary, title, YesNo | IconInformation) == Yes)
                    {
                        stage = "reopening Stream Deck";
                        _ = Process.StartAndForget(new ProcessStartInfo(streamDeckPath)
                        {
                            InheritedHandles = [],
                            StartDetached = true
                        });
                    }
                }
                else
                {
                    _ = MessageBox(0, summary, title, IconInformation);
                }
            }
            finally
            {
                mutex.ReleaseMutex();
            }
        }
        catch (Exception ex)
        {
            LegacyMigrationLog.WriteEvent(logPath, $"Failed while {stage}; migrationStage={progress.Stage}; exception={ex.GetType().Name}.");
            _ = MessageBox(0, Text(messages, "Failed", "Profile conversion failed. No further changes will be made.")
                + "\n\n" + ex.Message, title, IconError);
        }
        finally
        {
            gate.Release();
        }
    }

    internal static bool WaitForStreamDeckExit(Func<bool> confirm, Func<bool> isRunning)
    {
        while (confirm())
        {
            if (!isRunning())
            {
                return true;
            }
        }
        return false;
    }

    private static bool StreamDeckIsRunning()
    {
        Process[] processes = Process.GetProcessesByName("StreamDeck");
        try
        {
            return processes.Length > 0;
        }
        finally
        {
            foreach (Process process in processes)
            {
                process.Dispose();
            }
        }
    }

    private static string? FindStreamDeckPath()
    {
        Process[] processes = Process.GetProcessesByName("StreamDeck");
        try
        {
            foreach (Process process in processes)
            {
                try
                {
                    string? path = process.MainModule?.FileName;
                    if (!string.IsNullOrEmpty(path))
                    {
                        return path;
                    }
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
                {
                    // The process may exit or deny access while it is being inspected.
                }
            }
            return null;
        }
        finally
        {
            foreach (Process process in processes)
            {
                process.Dispose();
            }
        }
    }

    private static JObject LoadMessages(string locale)
    {
        string normalized = locale is "de" or "fr" or "es" ? locale : "en";
        try
        {
            JObject root = JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, normalized + ".json")));
            return root["Localization"]?["PropertyInspector"]?["ControlPanel"]?["Migration"] as JObject ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            return [];
        }
    }

    private static string Text(JObject messages, string key, string fallback) => messages.Value<string>(key) ?? fallback;
}
