using System.Runtime.InteropServices;
using System.Text;
using KeyFix.Core.Models;

namespace KeyFix.Core.Keyboard;

/// <summary>
/// Enumerates installed Windows keyboard layouts and builds immutable character tables with the
/// Win32 layout API (GetKeyboardLayoutList + MapVirtualKeyEx + ToUnicodeEx).
/// </summary>
public sealed class WindowsLayoutProvider
{
    private const uint KLF_NOTELLSHELL = 0x00000080;
    private static readonly byte[] ScanCodes = BuildScanCodeList();
    private static readonly object BuildLock = new();
    private readonly Dictionary<IntPtr, KeyboardLayout> _byHandle = new();

    public IReadOnlyList<KeyboardLayout> Installed { get; private set; } = Array.Empty<KeyboardLayout>();

    public static WindowsLayoutProvider Create()
    {
        var provider = new WindowsLayoutProvider();
        provider.Refresh();
        return provider;
    }

    public void Refresh()
    {
        var layouts = new List<KeyboardLayout>();
        try
        {
            var handles = new IntPtr[128];
            int count = Native.GetKeyboardLayoutList(handles.Length, handles);
            var seen = new HashSet<long>();
            for (int i = 0; i < count; i++)
            {
                var hkl = handles[i];
                if (hkl == IntPtr.Zero || !seen.Add(hkl.ToInt64())) continue;
                try
                {
                    layouts.Add(BuildFromHandle(hkl));
                }
                catch
                {
                    // A layout that cannot be inspected is skipped; built-in fallbacks remain available.
                }
            }
        }
        catch
        {
            // Layout enumeration is best-effort; callers can still use built-in tables.
        }

        Installed = layouts;
    }

    /// <summary>Builds (and caches) a table for a layout handle seen at runtime.</summary>
    public KeyboardLayout Resolve(IntPtr hkl)
    {
        lock (BuildLock)
        {
            if (hkl != IntPtr.Zero && _byHandle.TryGetValue(hkl, out var cached)) return cached;

            try
            {
                var built = BuildFromHandle(hkl);
                if (hkl != IntPtr.Zero) _byHandle[hkl] = built;
                return built;
            }
            catch
            {
                return BuiltInLayouts.EnglishUs;
            }
        }
    }

    public KeyboardLayout? FindByLanguage(int languageId)
    {
        return Installed.FirstOrDefault(l => l.LanguageId == languageId);
    }

    public KeyboardLayout? FindPersian()
    {
        return Installed.FirstOrDefault(l => l.LanguageId == 0x0429)
               ?? Installed.FirstOrDefault(l => l.IsPersian && !l.IsEnglish);
    }

    public KeyboardLayout? FindEnglish()
    {
        return Installed.FirstOrDefault(l => l.LanguageId == 0x0409)
               ?? Installed.FirstOrDefault(l => l.IsEnglish);
    }

    public (KeyboardLayout Persian, KeyboardLayout English) GetConversionPair(
        string? preferredPersianId = null,
        string? preferredEnglishId = null)
    {
        Refresh();
        var persian = FindById(preferredPersianId) ?? FindPersian();
        var english = FindById(preferredEnglishId) ?? FindEnglish();

        persian ??= BuiltInLayouts.PersianStandard;
        english ??= BuiltInLayouts.EnglishUs;

        if (!persian.HasLetters) persian = BuiltInLayouts.PersianStandard;
        if (!english.HasLetters) english = BuiltInLayouts.EnglishUs;
        return (persian, english);
    }

    private KeyboardLayout? FindById(string? layoutId)
    {
        if (string.IsNullOrWhiteSpace(layoutId)) return null;
        var cleaned = layoutId.Trim();
        if (cleaned.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) cleaned = cleaned[2..];
        if (int.TryParse(cleaned, System.Globalization.NumberStyles.HexNumber, null, out var value))
            return Installed.FirstOrDefault(l => l.LanguageId == (value & 0xFFFF));
        return null;
    }

    private static KeyboardLayout BuildFromHandle(IntPtr hkl)
    {
        int langId = (int)(hkl.ToInt64() & 0xFFFF);
        string layoutId = $"{langId:X8}";
        string name = LayoutDisplayName(langId, layoutId);
        var slots = BuildSlots(hkl);
        return new KeyboardLayout(hkl, langId, name, layoutId, slots);
    }

    internal static List<KeySlot> BuildSlots(IntPtr hkl)
    {
        var slots = new List<KeySlot>(128);
        var state = new byte[256];
        var buffer = new StringBuilder(16);
        foreach (byte scan in ScanCodes)
        {
            uint vk = Native.MapVirtualKeyEx(scan, Native.MAPVK_VSC_TO_VK_EX, hkl);
            if (vk == 0) continue;

            foreach (var shiftState in new[] { KeyShiftState.None, KeyShiftState.Shift, KeyShiftState.Caps, KeyShiftState.ShiftCaps })
            {
                Array.Clear(state);
                if ((shiftState & KeyShiftState.Shift) != 0) state[Native.VK_SHIFT] = 0x80;
                if ((shiftState & KeyShiftState.Caps) != 0) state[Native.VK_CAPITAL] = 0x01;

                buffer.Clear();
                int result;
                try
                {
                    result = Native.ToUnicodeEx(vk, scan, state, buffer, buffer.Capacity, 0, hkl);
                }
                catch
                {
                    continue;
                }

                if (result < 0)
                {
                    // Dead key: flush it so it cannot leak into the next probe.
                    FlushDeadKey(hkl, state);
                    continue;
                }

                if (result != 1) continue;
                char c = buffer.Length > 0 ? buffer[0] : '\0';
                if (c == '\0' || char.IsControl(c)) continue;
                slots.Add(new KeySlot(scan, shiftState, c));
            }
        }

        return slots;
    }

    private static void FlushDeadKey(IntPtr hkl, byte[] state)
    {
        try
        {
            uint spaceVk = Native.MapVirtualKeyEx(0x39, Native.MAPVK_VSC_TO_VK_EX, hkl);
            if (spaceVk == 0) spaceVk = 0x20;
            var flush = new StringBuilder(8);
            Native.ToUnicodeEx(spaceVk, 0x39, state, flush, flush.Capacity, 0, hkl);
        }
        catch
        {
            // ignored
        }
    }

    private static byte[] BuildScanCodeList()
    {
        var list = new List<byte>();
        // Number row and backspace, tab, QWERTY, ASDF, ZXCV and common OEM keys.
        for (byte b = 0x02; b <= 0x0D; b++) list.Add(b);
        for (byte b = 0x10; b <= 0x1C; b++) list.Add(b);
        list.Add(0x1E);
        for (byte b = 0x1E; b <= 0x28; b++) if (!list.Contains(b)) list.Add(b);
        for (byte b = 0x29; b <= 0x35; b++) list.Add(b);
        // Space is essential for word boundaries in the in-memory typing buffer.
        list.Add(0x39);
        // Some non-US layouts place letters on the OEM-102 key.
        list.Add(0x56);
        return list.Distinct().OrderBy(x => x).ToArray();
    }

    private static string LayoutDisplayName(int languageId, string layoutId)
    {
        string cultureName;
        try
        {
            cultureName = new System.Globalization.CultureInfo(languageId).DisplayName;
        }
        catch
        {
            cultureName = layoutId;
        }

        return languageId switch
        {
            0x0429 => "فارسی استاندارد",
            0x0409 => "English US",
            _ => string.IsNullOrWhiteSpace(cultureName) ? layoutId : cultureName
        };
    }

    private static class Native
    {
        public const uint MAPVK_VSC_TO_VK_EX = 3;
        public const byte VK_SHIFT = 0x10;
        public const byte VK_CAPITAL = 0x14;

        [DllImport("user32.dll")]
        public static extern int GetKeyboardLayoutList(int count, [Out] IntPtr[] layouts);

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKeyEx(uint code, uint mapType, IntPtr hkl);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern int ToUnicodeEx(
            uint virtualKey,
            uint scanCode,
            byte[] keyboardState,
            [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder receivingBuffer,
            int bufferSize,
            uint flags,
            IntPtr hkl);
    }
}

/// <summary>
/// Deterministic tables for the standard Windows Persian layout and US English. They are used when
/// a layout is not installed and by unit tests, so conversion never depends on the test machine.
/// The tables were verified against ToUnicodeEx on Windows 10/11 (Persian Standard 00000429).
/// </summary>
public static class BuiltInLayouts
{
    public static KeyboardLayout EnglishUs { get; } = CreateEnglishUs();
    public static KeyboardLayout PersianStandard { get; } = CreatePersianStandard();

    private static KeyboardLayout CreateEnglishUs()
    {
        var slots = new List<KeySlot>();
        AddUsRow(slots, 0x10, "qwertyuiop");
        AddUsRow(slots, 0x1E, "asdfghjkl");
        AddUsRow(slots, 0x2C, "zxcvbnm");

        // Digits and punctuation.
        string digits = "1234567890";
        for (int i = 0; i < digits.Length; i++)
            Add(slots, (byte)(0x02 + i), digits[i], digits[i]);
        Add(slots, 0x0C, '-', '_');
        Add(slots, 0x0D, '=', '+');
        Add(slots, 0x1A, '[', '{');
        Add(slots, 0x1B, ']', '}');
        Add(slots, 0x27, ';', ':');
        Add(slots, 0x28, '\'', '"');
        Add(slots, 0x29, '`', '~');
        Add(slots, 0x2B, '\\', '|');
        Add(slots, 0x33, ',', '<');
        Add(slots, 0x34, '.', '>');
        Add(slots, 0x35, '/', '?');
        Add(slots, 0x39, ' ', ' ');

        return new KeyboardLayout(IntPtr.Zero, 0x0409, "English US (داخلی)", "00000409", slots, true);
    }

    private static KeyboardLayout CreatePersianStandard()
    {
        var slots = new List<KeySlot>();
        // Verified ToUnicodeEx output for Windows "Persian Standard" 00000429.
        var unshifted = new (byte Scan, char C)[] { (0x02,'1'),(0x03,'2'),(0x04,'3'),(0x05,'4'),(0x06,'5'),(0x07,'6'),(0x08,'7'),(0x09,'8'),(0x0A,'9'),(0x0B,'0') };
        foreach (var (scan, c) in unshifted) Add(slots, scan, c, c);

        var map = new (byte Scan, char Lower, char Upper)[]
        {
            (0x10,'ض','ً'), (0x11,'ص','ٌ'), (0x12,'ث','ٍ'), (0x13,'ق','\0'),
            (0x14,'ف','،'), (0x15,'غ','؛'), (0x16,'ع',','), (0x17,'ه',']'),
            (0x18,'خ','['), (0x19,'ح','\\'), (0x1A,'ج','}'), (0x1B,'چ','{'),
            (0x1E,'ش','َ'), (0x1F,'س','ُ'), (0x20,'ی','ِ'), (0x21,'ب','ّ'),
            (0x22,'ل','ۀ'), (0x23,'ا','آ'), (0x24,'ت','ـ'), (0x25,'ن','«'),
            (0x26,'م','»'), (0x27,'ک',':'), (0x28,'گ','"'), (0x29,'÷','×'),
            (0x2B,'پ','|'), (0x2C,'ظ','ة'), (0x2D,'ط','ي'), (0x2E,'ز','ژ'),
            (0x2F,'ر','ؤ'), (0x30,'ذ','إ'), (0x31,'د','أ'), (0x32,'ئ','ء'),
            (0x33,'و','<'), (0x34,'.','>'), (0x35,'/','؟'), (0x0C,'-','_'),
            (0x0D,'=','+'), (0x39,' ',' ')
        };

        foreach (var (scan, lower, upper) in map)
        {
            Add(slots, scan, lower, upper);
        }

        return new KeyboardLayout(IntPtr.Zero, 0x0429, "فارسی استاندارد (داخلی)", "00000429", slots, true);
    }

    private static void AddUsRow(List<KeySlot> slots, byte firstScan, string lower)
    {
        for (int i = 0; i < lower.Length; i++)
        {
            char c = lower[i];
            Add(slots, (byte)(firstScan + i), c, char.ToUpperInvariant(c));
        }
    }

    private static void Add(List<KeySlot> slots, byte scan, char lower, char upper)
    {
        if (lower != '\0')
        {
            slots.Add(new KeySlot(scan, KeyShiftState.None, lower));
            if (char.IsLetter(lower)) slots.Add(new KeySlot(scan, KeyShiftState.Caps, char.ToUpperInvariant(lower)));
        }

        if (upper != '\0' && upper != lower)
        {
            slots.Add(new KeySlot(scan, KeyShiftState.Shift, upper));
            if (char.IsLetter(upper)) slots.Add(new KeySlot(scan, KeyShiftState.ShiftCaps, lower));
        }
    }
}
