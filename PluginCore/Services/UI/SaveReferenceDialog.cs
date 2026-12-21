using System.ComponentModel;
using System.Runtime.InteropServices;
using Newtonsoft.Json.Linq;

namespace SCStreamDeck.Services.UI;

internal static class SaveReferenceDialog
{
    private const string DefaultDialogTitle = "Export Profile Reference";

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OpenFileName
    {
        public int Size;
        public IntPtr Owner;
        public IntPtr Instance;
        public IntPtr Filter;
        public IntPtr CustomFilter;
        public int MaxCustomFilter;
        public int FilterIndex;
        public IntPtr File;
        public int MaxFile;
        public IntPtr FileTitle;
        public int MaxFileTitle;
        public IntPtr InitialDirectory;
        public IntPtr Title;
        public int Flags;
        public short FileOffset;
        public short FileExtension;
        public IntPtr DefaultExtension;
        public IntPtr CustomData;
        public IntPtr Hook;
        public IntPtr TemplateName;
        public IntPtr Reserved;
        public int ReservedValue;
        public int FlagsEx;
    }

    [DllImport("comdlg32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetSaveFileNameW")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSaveFileName(ref OpenFileName file);

    [DllImport("comdlg32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int CommDlgExtendedError();

    internal static string LoadDialogTitle(string locale)
    {
        string? title = TryLoadDialogTitle(locale);
        if (!string.IsNullOrWhiteSpace(title))
            return title;

        title = TryLoadDialogTitle("en");
        return string.IsNullOrWhiteSpace(title) ? DefaultDialogTitle : title;
    }

    internal static string ResolveDialogTitle(JObject localeMessages)
    {
        ArgumentNullException.ThrowIfNull(localeMessages);
        return TryResolveDialogTitle(localeMessages) ?? DefaultDialogTitle;
    }

    private static string? TryLoadDialogTitle(string locale)
    {
        try
        {
            string path = Path.Combine(AppContext.BaseDirectory, $"{locale}.json");
            if (!File.Exists(path))
                return null;

            return TryResolveDialogTitle(JObject.Parse(File.ReadAllText(path)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
        {
            return null;
        }
    }

    private static string? TryResolveDialogTitle(JObject localeMessages)
    {
        string? title = localeMessages
            .SelectToken("Localization.PropertyInspector.ControlPanel.AgentExport.DialogTitle")
            ?.Value<string>()?.Trim();
        return string.IsNullOrWhiteSpace(title) ? null : title;
    }

    internal static Task<string?> ChooseAsync(string dialogTitle)
    {
        TaskCompletionSource<string?> result = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Thread thread = new(() =>
        {
            IntPtr buffer = IntPtr.Zero;
            IntPtr filter = IntPtr.Zero;
            IntPtr initialDirectory = IntPtr.Zero;
            IntPtr title = IntPtr.Zero;
            IntPtr extension = IntPtr.Zero;
            try
            {
                buffer = Marshal.AllocHGlobal(32768 * sizeof(char));
                char[] initialName = "SCStreamDeck-reference.md\0".ToCharArray();
                Marshal.Copy(initialName, 0, buffer, initialName.Length);
                filter = Marshal.StringToHGlobalUni("Markdown (*.md)\0*.md\0\0");
                initialDirectory = Marshal.StringToHGlobalUni(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
                title = Marshal.StringToHGlobalUni(dialogTitle);
                extension = Marshal.StringToHGlobalUni("md");
                OpenFileName dialog = new()
                {
                    Size = Marshal.SizeOf<OpenFileName>(),
                    Filter = filter,
                    FilterIndex = 1,
                    File = buffer,
                    MaxFile = 32768,
                    InitialDirectory = initialDirectory,
                    Title = title,
                    Flags = 0x00000800 | 0x00080000 | 0x00000008 | 0x00000002,
                    DefaultExtension = extension
                };
                if (GetSaveFileName(ref dialog))
                    result.TrySetResult(Marshal.PtrToStringUni(buffer));
                else if (CommDlgExtendedError() is int error and not 0)
                    result.TrySetException(new Win32Exception(error, "Could not open the save dialog."));
                else
                    result.TrySetResult(null);
            }
            catch (Exception ex)
            {
                result.TrySetException(ex);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
                Marshal.FreeHGlobal(filter);
                Marshal.FreeHGlobal(initialDirectory);
                Marshal.FreeHGlobal(title);
                Marshal.FreeHGlobal(extension);
            }
        })
        { IsBackground = true, Name = "SCStreamDeck reference save dialog" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return result.Task;
    }
}
