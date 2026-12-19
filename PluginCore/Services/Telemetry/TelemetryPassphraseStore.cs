using System.Security;
using System.Security.Cryptography;
using System.Text;
using SCStreamDeck.Logging;
using SCStreamDeck.Models;

namespace SCStreamDeck.Services.Telemetry;

internal interface ITelemetryPassphraseStore
{
    string? Load(SCChannel channel);
    void Save(SCChannel channel, string? passphrase);
}

internal sealed class TelemetryPassphraseStore(string directory) : ITelemetryPassphraseStore
{
    public TelemetryPassphraseStore(SCChannel initialChannel) : this(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ROBdk97", "SCStreamDeck"))
    {
        MigrateLegacyPassphrase(initialChannel);
    }

    public string? Load(SCChannel channel)
    {
        string path = GetPath(channel);
        try
        {
            byte[] plaintext = ProtectedData.Unprotect(File.ReadAllBytes(path), null, DataProtectionScope.CurrentUser);
            try
            {
                return Encoding.UTF8.GetString(plaintext);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException or SecurityException)
        {
            Log.Warn("[Telemetry] Saved passphrase could not be loaded. Enter it again in the Control Panel.");
            return null;
        }
    }

    public void Save(SCChannel channel, string? passphrase)
    {
        string path = GetPath(channel);
        if (string.IsNullOrEmpty(passphrase))
        {
            try
            {
                File.Delete(path);
            }
            catch (DirectoryNotFoundException)
            {
                return;
            }
            return;
        }

        byte[] plaintext = Encoding.UTF8.GetBytes(passphrase);
        byte[] encrypted;
        try
        {
            encrypted = ProtectedData.Protect(plaintext, null, DataProtectionScope.CurrentUser);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }

        Directory.CreateDirectory(directory);
        string temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllBytes(temporaryPath, encrypted);
            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporaryPath);
        }

    }

    internal void MigrateLegacyPassphrase(SCChannel channel)
    {
        string path = GetPath(channel);
        string legacyPath = Path.Combine(directory, "telemetry-passphrase.bin");
        try
        {
            if (File.Exists(path))
            {
                File.Delete(legacyPath);
            }
            else
            {
                File.Move(legacyPath, path);
            }
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            Log.Warn("[Telemetry] The old saved passphrase could not be migrated. Enter it again in the Control Panel.");
        }
    }

    private string GetPath(SCChannel channel)
    {
        if (!Enum.IsDefined(channel))
        {
            throw new ArgumentOutOfRangeException(nameof(channel));
        }
        return Path.Combine(directory, $"telemetry-passphrase-{channel.GetFolderName()}.bin");
    }
}
