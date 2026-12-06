using System.Text;
using KeyFix.Core.Text;

namespace KeyFix.Core.Buffers;

/// <summary>
/// In-memory, bounded record of what the user typed in the current editing context. It never touches
/// disk, and is cleared on Enter, navigation keys, window changes and when input is paused for long.
/// </summary>
public sealed class TypingBuffer
{
    public const int DefaultCapacity = 256;
    private readonly StringBuilder _text = new(DefaultCapacity);
    private readonly int _capacity;
    private readonly object _gate = new();

    public TypingBuffer(int capacity = DefaultCapacity)
    {
        _capacity = Math.Max(32, capacity);
    }

    public IntPtr WindowHandle { get; private set; }
    public int ProcessId { get; private set; }
    public IntPtr LastLayoutHandle { get; private set; }
    public int LastLayoutLanguageId { get; private set; }
    public long Revision { get; private set; }
    public long InputSequence { get; private set; }
    public DateTime LastInputUtc { get; private set; } = DateTime.MinValue;

    public string Text
    {
        get { lock (_gate) return _text.ToString(); }
    }

    public int Length
    {
        get { lock (_gate) return _text.Length; }
    }

    public bool IsEmpty => Length == 0;

    public bool IsContext(IntPtr windowHandle, int processId)
    {
        lock (_gate) return WindowHandle == windowHandle && ProcessId == processId;
    }

    public void SetContext(IntPtr windowHandle, int processId)
    {
        lock (_gate)
        {
            if (WindowHandle == windowHandle && ProcessId == processId) return;
            WindowHandle = windowHandle;
            ProcessId = processId;
            ClearCore();
        }
    }

    public void Append(char c, IntPtr layoutHandle, int layoutLanguageId)
    {
        lock (_gate)
        {
            if (_text.Length >= _capacity) _text.Remove(0, _text.Length - _capacity + 1);
            _text.Append(c);
            LastLayoutHandle = layoutHandle;
            LastLayoutLanguageId = layoutLanguageId;
            TouchCore();
        }
    }

    public void Backspace()
    {
        lock (_gate)
        {
            if (_text.Length > 0) _text.Length--;
            TouchCore();
        }
    }

    public void Reset()
    {
        lock (_gate)
        {
            ClearCore();
        }
    }

    /// <summary>Call for navigation keys, Enter, Tab, Escape or mouse clicks.</summary>
    public void ResetForNavigation()
    {
        lock (_gate)
        {
            ClearCore();
            TouchCore();
        }
    }

    public void Touch()
    {
        lock (_gate)
        {
            TouchCore();
        }
    }

    public TypingSegment? GetLastSegment(Models.TextUnit unit)
    {
        lock (_gate)
        {
            return BuildSegment(_text.ToString(), unit);
        }
    }

    /// <summary>
    /// Updates the buffer after KeyFix itself replaced a suffix, so subsequent typing and undo checks
    /// remain consistent without counting our injected keystrokes.
    /// </summary>
    public void ApplyReplacement(TypingSegment segment, string replacementCore)
    {
        lock (_gate)
        {
            var full = segment.FullText;
            int start = _text.Length - full.Length;
            if (start < 0 || start != segment.StartIndex)
            {
                // The buffer changed while the fix was being prepared; keep it safe by resetting.
                ClearCore();
                return;
            }

            _text.Remove(start, full.Length);
            _text.Append(segment.Prefix);
            _text.Append(replacementCore);
            _text.Append(segment.Suffix);
            Revision++;
            LastInputUtc = DateTime.UtcNow;
        }
    }

    public void MarkExternalChange()
    {
        lock (_gate) Revision++;
    }

    private void ClearCore()
    {
        _text.Clear();
        Revision++;
        LastInputUtc = DateTime.UtcNow;
    }

    private void TouchCore()
    {
        Revision++;
        InputSequence++;
        LastInputUtc = DateTime.UtcNow;
    }

    private static TypingSegment? BuildSegment(string text, Models.TextUnit unit)
    {
        if (text.Length == 0) return null;

        if (unit == Models.TextUnit.Line)
        {
            int lineStart = text.LastIndexOf('\n') + 1;
            int end = text.Length;
            int prefixEnd = lineStart;
            while (prefixEnd < end && char.IsWhiteSpace(text[prefixEnd])) prefixEnd++;
            int coreEnd = end;
            while (coreEnd > prefixEnd && char.IsWhiteSpace(text[coreEnd - 1])) coreEnd--;
            if (coreEnd <= prefixEnd) return null;

            string prefix = text[lineStart..prefixEnd];
            string core = text[prefixEnd..coreEnd];
            string suffix = text[coreEnd..end];
            return new TypingSegment(prefix, core, suffix, lineStart);
        }

        int suffixEnd = text.Length;
        while (suffixEnd > 0 && char.IsWhiteSpace(text[suffixEnd - 1])) suffixEnd--;
        if (suffixEnd == 0) return null;

        // Walk back over trailing punctuation, then over the word characters.
        int tokenEnd = suffixEnd;
        int punctGuard = 0;
        while (tokenEnd > 0 && IsTrailingPunctuation(text[tokenEnd - 1]) && punctGuard < 4)
        {
            tokenEnd--;
            punctGuard++;
        }

        int wordStart = tokenEnd;
        while (wordStart > 0 && IsWordCharacter(text[wordStart - 1])) wordStart--;
        if (wordStart == tokenEnd) return null;

        string wordCore = text[wordStart..suffixEnd];
        string trailing = text[suffixEnd..];
        return new TypingSegment(string.Empty, wordCore, trailing, wordStart);
    }

    private static bool IsWordCharacter(char c) =>
        char.IsLetter(c) || c == '\u200C' || c == '\'' || c == '\u200D';

    private static bool IsTrailingPunctuation(char c) =>
        c is '.' or ',' or '!' or '?' or ';' or ':' or ')' or ']' or '}' or '»' or '«' or '،' or '؛' or '؟';
}

public sealed record TypingSegment(string Prefix, string Core, string Suffix, int StartIndex)
{
    public string FullText => Prefix + Core + Suffix;

    public int DeleteElementCount => PersianText.CountTextElements(FullText);

    public string WordOnly
    {
        get
        {
            int start = 0;
            int end = Core.Length;
            while (start < end && !char.IsLetter(Core[start]) && Core[start] != '\u200C') start++;
            while (end > start && !char.IsLetter(Core[end - 1]) && Core[end - 1] != '\u200C') end--;
            return Core[start..end];
        }
    }
}
