using System.Reflection;
using System.Runtime.InteropServices;
using BarRaider.SdTools;
using SCStreamDeck.Infrastructure;
using SCStreamDeck.Logging;
using SCStreamDeck.Models;
using SCStreamDeck.Services.Core;
using SCStreamDeck.Services.UI;

namespace SCStreamDeck;

internal static class Program
{
    private static async Task Main(string[] args)
    {
        if (args.Length == 4 && args[0] == LegacyMigrationHelper.Argument &&
            Enum.TryParse(args[3], true, out SCChannel channel) && Enum.IsDefined(channel))
        {
            await LegacyMigrationHelper.RunAsync(args[1], args[2], channel);
            return;
        }

        Log.Initialize((level, message) =>
        {
            TracingLevel tracingLevel = level switch
            {
                Log.Level.Debug => TracingLevel.DEBUG,
                Log.Level.Info => TracingLevel.INFO,
                Log.Level.Warn => TracingLevel.WARN,
                Log.Level.Error => TracingLevel.ERROR,
                _ => TracingLevel.INFO
            };

            Logger.Instance.LogMessage(tracingLevel, message);
        });

        Log.Info(StartupSummary());

        // Uncomment this line of code to allow for debugging
        //while (!System.Diagnostics.Debugger.IsAttached) { System.Threading.Thread.Sleep(100); }

        // Initialize DI container & pre-initialize services before StreamDeck connection
        ServiceConfiguration.BuildAndInitialize();
        InitializationService initService = ServiceLocator.GetService<InitializationService>();

        try
        {
            InitializationResult result = await initService.EnsureInitializedAsync();

            if (!result.IsSuccess)
            {
                Log.Warn($"[Program] Pre-initialization failed: {result.ErrorMessage}");
            }
        }
        catch (Exception ex)
        {
            Log.Err($"[Program] Pre-initialization exception: {ex.Message}", ex);
        }

        await using RunningGameChannelService runningGame = ServiceLocator.GetService<RunningGameChannelService>();
        runningGame.Start();
        SDWrapper.Run(args);
    }

    internal static string StartupSummary()
    {
        Assembly assembly = typeof(Program).Assembly;
        string version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString() ?? "unknown";
        return $"[Program] Starting plugin {version}; {RuntimeInformation.FrameworkDescription}; " +
               $"process architecture {RuntimeInformation.ProcessArchitecture}; OS {RuntimeInformation.OSDescription}";
    }
}
