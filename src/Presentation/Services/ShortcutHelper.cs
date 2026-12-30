using System.Windows.Input;

namespace NexusTerm.Presentation.Services;

/// <summary>
/// Parses and matches customizable keyboard shortcut gestures (e.g. "Ctrl+Shift+P", "R").
/// </summary>
public static class ShortcutHelper
{
    public static bool TryParse(string? gesture, out ModifierKeys modifiers, out Key key)
    {
        modifiers = ModifierKeys.None;
        key = Key.None;

        if (string.IsNullOrWhiteSpace(gesture))
        {
            return false;
        }

        var parts = gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in parts)
        {
            if (part.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
                part.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= ModifierKeys.Control;
            }
            else if (part.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= ModifierKeys.Shift;
            }
            else if (part.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= ModifierKeys.Alt;
            }
            else if (part.Equals("Win", StringComparison.OrdinalIgnoreCase) ||
                     part.Equals("Windows", StringComparison.OrdinalIgnoreCase))
            {
                modifiers |= ModifierKeys.Windows;
            }
            else if (Enum.TryParse<Key>(part, ignoreCase: true, out var parsedKey))
            {
                key = parsedKey;
            }
            else
            {
                return false;
            }
        }

        return key != Key.None;
    }

    public static bool MatchesVirtualKey(string? gesture, int virtualKey, ModifierKeys activeModifiers)
    {
        if (!TryParse(gesture, out var expectedMods, out var expectedKey))
        {
            return false;
        }

        // Ignore Shift when the shortcut itself has no Control/Alt/Win modifiers so 'r' and 'R' both work
        var normalizedActive = activeModifiers;
        var normalizedExpected = expectedMods;
        if ((normalizedExpected & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0 &&
            (normalizedActive & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0)
        {
            normalizedActive &= ~ModifierKeys.Shift;
            normalizedExpected &= ~ModifierKeys.Shift;
        }

        if (normalizedActive != normalizedExpected)
        {
            return false;
        }

        return KeyInterop.VirtualKeyFromKey(expectedKey) == virtualKey;
    }

    public static string Format(ModifierKeys modifiers, Key key)
    {
        var parts = new List<string>();
        if (modifiers.HasFlag(ModifierKeys.Control))
        {
            parts.Add("Ctrl");
        }

        if (modifiers.HasFlag(ModifierKeys.Shift))
        {
            parts.Add("Shift");
        }

        if (modifiers.HasFlag(ModifierKeys.Alt))
        {
            parts.Add("Alt");
        }

        if (modifiers.HasFlag(ModifierKeys.Windows))
        {
            parts.Add("Win");
        }

        parts.Add(key.ToString());
        return string.Join("+", parts);
    }
}
