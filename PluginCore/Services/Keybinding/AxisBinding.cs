using SCStreamDeck.Common;
using SCStreamDeck.Models;
using WindowsInput.Native;

namespace SCStreamDeck.Services.Keybinding;

internal static class AxisBinding
{
    internal const int CacheVersion = 1;

    internal static IEnumerable<string> GetMouseBindings(KeybindingAction action) =>
        GetMouseBindings(action.KeyboardBinding, action.MouseBinding);

    internal static IEnumerable<string> GetMouseBindings(string keyboard, string mouse) =>
        new[] { keyboard, mouse }
            .Select(binding => binding.Trim().ToLowerInvariant())
            .Where(binding => binding.Split('+', StringSplitOptions.TrimEntries).Any(token => GetMouseOutput(token) != null))
            .Distinct(StringComparer.Ordinal);

    internal static string? GetMouseOutput(string binding)
    {
        string token = binding.StartsWith("mo1_", StringComparison.Ordinal) ? binding[4..] : binding;
        return token is "maxis_x" or "maxis_y" or "maxis_z" or "mwheel" or "mwheel_up" or "mwheel_down" ? token : null;
    }

    internal static bool TryParse(string binding, out string output, out DirectInputKeyCode[] keys)
    {
        output = string.Empty;
        keys = [];
        if (string.IsNullOrWhiteSpace(binding)) return false;
        string[] tokens = binding.Trim().ToLowerInvariant().Split('+', StringSplitOptions.TrimEntries);
        List<DirectInputKeyCode> parsedKeys = [];
        foreach (string token in tokens)
        {
            string? axis = GetMouseOutput(token);
            if (axis != null)
            {
                if (output.Length != 0) return false;
                output = axis;
            }
            else if (SCKeyToDirectInputMapper.TryGetDirectInputKeyCode(token, out DirectInputKeyCode key) &&
                     !parsedKeys.Contains(key))
            {
                parsedKeys.Add(key);
            }
            else return false;
        }
        keys = [.. parsedKeys];
        return output.Length != 0;
    }

    internal static bool TryResolve(string? selection, KeybindingAction? action, out string output, out DirectInputKeyCode[] keys)
    {
        output = string.Empty;
        keys = [];
        if (string.IsNullOrWhiteSpace(selection)) return false;
        int separator = selection.LastIndexOf('|');
        if (separator <= 0) return false;
        string binding = selection[(separator + 1)..];
        return action != null && GetMouseBindings(action).Contains(binding, StringComparer.Ordinal) &&
               TryParse(binding, out output, out keys);
    }

    internal static string? ResolveOutput(string? selection, KeybindingAction action)
    {
        return TryResolve(selection, action, out string output, out _) ? output : null;
    }
}
