using System.Collections.ObjectModel;
using KeyFix.Core.Models;
using KeyFix.Core.Text;

namespace KeyFix.Core.Keyboard;

[Flags]
public enum KeyShiftState : byte
{
    None = 0,
    Shift = 1,
    Caps = 2,
    ShiftCaps = Shift | Caps
}

public readonly record struct KeySlot(byte ScanCode, KeyShiftState Shift, char Character);

/// <summary>
/// An immutable character table for one Windows keyboard layout. The table is built once with
/// ToUnicodeEx/MapVirtualKeyEx and then used without touching keyboard state on every keystroke.
/// </summary>
public sealed class KeyboardLayout
{
    private readonly Dictionary<(byte ScanCode, KeyShiftState Shift), char> _slots;

    public KeyboardLayout(
        IntPtr handle,
        int languageId,
        string displayName,
        string layoutId,
        IEnumerable<KeySlot> slots,
        bool isBuiltIn = false)
    {
        Handle = handle;
        LanguageId = languageId;
        DisplayName = displayName;
        LayoutId = layoutId;
        IsBuiltIn = isBuiltIn;
        var dictionary = new Dictionary<(byte, KeyShiftState), char>();
        foreach (var slot in slots)
        {
            if (slot.Character == '\0') continue;
            dictionary[(slot.ScanCode, slot.Shift)] = slot.Character;
        }

        _slots = dictionary;
        Slots = new ReadOnlyCollection<KeySlot>(
            dictionary.Select(kv => new KeySlot(kv.Key.Item1, kv.Key.Item2, kv.Value)).ToList());
    }

    public IntPtr Handle { get; }
    public int LanguageId { get; }
    public string DisplayName { get; }
    public string LayoutId { get; }
    public bool IsBuiltIn { get; }
    public IReadOnlyList<KeySlot> Slots { get; }

    public LanguageKind LanguageKind
    {
        get
        {
            int primary = LanguageId & 0x3FF;
            return primary switch
            {
                0x29 => LanguageKind.Persian,
                0x09 => LanguageKind.English,
                _ => LanguageKind.Unknown
            };
        }
    }

    public bool IsPersian => (LanguageId & 0x3FF) == 0x29;
    public bool IsEnglish => (LanguageId & 0x3FF) == 0x09;

    public char? GetCharacter(byte scanCode, bool shift, bool capsLock)
    {
        var state = KeyShiftState.None;
        if (shift) state |= KeyShiftState.Shift;
        if (capsLock) state |= KeyShiftState.Caps;
        return _slots.TryGetValue((scanCode, state), out var c) ? c : null;
    }

    public char? GetCharacter(byte scanCode, KeyShiftState state) =>
        _slots.TryGetValue((scanCode, state), out var c) ? c : null;

    public string LayoutIdText => IsBuiltIn ? LayoutId : $"0x{LanguageId:X8}";

    public bool HasLetters => Slots.Any(s => char.IsLetter(s.Character));

    /// <summary>Physical key positions that carry letters in both layouts are the basis of conversion.</summary>
    public override string ToString() =>
        $"{DisplayName} ({LayoutIdText}){(IsBuiltIn ? " [built-in]" : string.Empty)}";
}
