namespace Pobratym.Panel;

/// <summary>
/// Turns the key a browser reports (KeyboardEvent.code) into the name of Unity's KeyCode,
/// which is what config.json holds and the client plugin reads.
/// </summary>
public static class KeyNames
{
    private static readonly Dictionary<string, string> Named = new()
    {
        ["ShiftLeft"] = "LeftShift", ["ShiftRight"] = "RightShift", ["ControlLeft"] = "LeftControl", ["ControlRight"] = "RightControl",
        ["AltLeft"] = "LeftAlt", ["AltRight"] = "RightAlt", ["CapsLock"] = "CapsLock", ["Tab"] = "Tab", ["Space"] = "Space",
        ["Backquote"] = "BackQuote", ["Minus"] = "Minus", ["Equal"] = "Equals", ["BracketLeft"] = "LeftBracket", ["BracketRight"] = "RightBracket",
        ["Semicolon"] = "Semicolon", ["Quote"] = "Quote", ["Comma"] = "Comma", ["Period"] = "Period", ["Slash"] = "Slash", ["Backslash"] = "Backslash",
        ["Insert"] = "Insert", ["Delete"] = "Delete", ["Home"] = "Home", ["End"] = "End", ["PageUp"] = "PageUp", ["PageDown"] = "PageDown",
        ["ArrowUp"] = "UpArrow", ["ArrowDown"] = "DownArrow", ["ArrowLeft"] = "LeftArrow", ["ArrowRight"] = "RightArrow",
        ["NumpadAdd"] = "KeypadPlus", ["NumpadSubtract"] = "KeypadMinus", ["NumpadMultiply"] = "KeypadMultiply", ["NumpadDivide"] = "KeypadDivide",
        ["NumpadDecimal"] = "KeypadPeriod", ["NumpadEnter"] = "KeypadEnter",
    };

    private static readonly Dictionary<string, string> Labels = new()
    {
        ["LeftShift"] = "Maiusc sinistro", ["RightShift"] = "Maiusc destro", ["LeftControl"] = "Ctrl sinistro", ["RightControl"] = "Ctrl destro",
        ["LeftAlt"] = "Alt sinistro", ["RightAlt"] = "Alt destro", ["CapsLock"] = "Bloc Maiusc", ["Space"] = "Spazio", ["BackQuote"] = "Tasto sotto Esc",
        ["Mouse2"] = "Mouse: tasto centrale", ["Mouse3"] = "Mouse: laterale indietro", ["Mouse4"] = "Mouse: laterale avanti",
        ["UpArrow"] = "Freccia su", ["DownArrow"] = "Freccia giù", ["LeftArrow"] = "Freccia sinistra", ["RightArrow"] = "Freccia destra",
        ["Insert"] = "Ins", ["Delete"] = "Canc", ["Home"] = "Inizio", ["End"] = "Fine", ["PageUp"] = "Pag su", ["PageDown"] = "Pag giù",
    };

    /// <summary>Null for a key that Unity has no name for, or that can't be held to talk.</summary>
    public static string? FromBrowser(string code)
    {
        if (Named.TryGetValue(code, out var name))
        {
            return name;
        }

        if (code.Length == 4 && code.StartsWith("Key", StringComparison.Ordinal) && char.IsAsciiLetterUpper(code[3]))
        {
            return code[3..];
        }

        if (code.Length == 6 && code.StartsWith("Digit", StringComparison.Ordinal) && char.IsAsciiDigit(code[5]))
        {
            return "Alpha" + code[5];
        }

        if (code.Length == 7 && code.StartsWith("Numpad", StringComparison.Ordinal) && char.IsAsciiDigit(code[6]))
        {
            return "Keypad" + code[6];
        }

        return code.Length is 2 or 3 && code[0] == 'F' && int.TryParse(code.AsSpan(1), out var number) && number is >= 1 and <= 15 ? code : null;
    }

    /// <summary>The browser counts middle as 1, back as 3 and forward as 4; Unity as 2, 3 and 4.</summary>
    public static string? FromMouse(long button) => button switch { 1 => "Mouse2", 3 => "Mouse3", 4 => "Mouse4", _ => null };

    public static string Label(string name) =>
        Labels.TryGetValue(name, out var label) ? label
        : name.StartsWith("Alpha", StringComparison.Ordinal) ? name[5..]
        : name.StartsWith("Keypad", StringComparison.Ordinal) ? "Tastierino " + name[6..]
        : name;
}
