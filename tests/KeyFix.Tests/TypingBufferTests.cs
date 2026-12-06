using KeyFix.Core.Buffers;
using KeyFix.Core.Models;

namespace KeyFix.Tests;

public class TypingBufferTests
{
    private static readonly IntPtr Layout = new(0x4290429);

    private static TypingBuffer CreateWith(string text)
    {
        var buffer = new TypingBuffer();
        buffer.SetContext(new IntPtr(123), 42);
        foreach (var c in text) buffer.Append(c, Layout, 0x0429);
        return buffer;
    }

    [Fact]
    public void LastWord_IncludesTrailingWhitespace()
    {
        var buffer = CreateWith("git sghl ");
        var segment = buffer.GetLastSegment(TextUnit.Word);
        Assert.NotNull(segment);
        Assert.Equal("sghl", segment!.Core);
        Assert.Equal(" ", segment.Suffix);
        Assert.Equal(5, segment.DeleteElementCount);
        Assert.Equal(4, segment.StartIndex);
    }

    [Fact]
    public void LastWord_PreservesTrailingPunctuation()
    {
        var buffer = CreateWith("sghl,");
        var segment = buffer.GetLastSegment(TextUnit.Word);
        Assert.NotNull(segment);
        Assert.Equal("sghl,", segment!.Core);
        Assert.Equal("sghl", segment.WordOnly);
        Assert.Equal(string.Empty, segment.Suffix);
    }

    [Fact]
    public void LastLine_IncludesSpacesBetweenWords()
    {
        var buffer = CreateWith("cd D:\\my projects  ");
        var segment = buffer.GetLastSegment(TextUnit.Line);
        Assert.NotNull(segment);
        Assert.Equal("cd D:\\my projects", segment!.Core);
        Assert.Equal("  ", segment.Suffix);
    }

    [Fact]
    public void Backspace_RemovesLastCharacter()
    {
        var buffer = CreateWith("abc");
        buffer.Backspace();
        Assert.Equal("ab", buffer.Text);
    }

    [Fact]
    public void ContextChange_ClearsBuffer()
    {
        var buffer = CreateWith("hello");
        buffer.SetContext(new IntPtr(999), 7);
        Assert.True(buffer.IsEmpty);
    }

    [Fact]
    public void ResetForNavigation_ClearsBuffer()
    {
        var buffer = CreateWith("hello");
        buffer.ResetForNavigation();
        Assert.True(buffer.IsEmpty);
    }

    [Fact]
    public void ApplyReplacement_UpdatesSuffixOnly()
    {
        var buffer = CreateWith("git sghl ");
        var segment = buffer.GetLastSegment(TextUnit.Word)!;
        buffer.ApplyReplacement(segment, "سلام");
        Assert.Equal("git سلام ", buffer.Text);
    }

    [Fact]
    public void ApplyReplacement_RejectsStaleSegments()
    {
        var buffer = CreateWith("sghl");
        var segment = buffer.GetLastSegment(TextUnit.Word)!;
        buffer.Append('!', Layout, 0x0429);
        buffer.ApplyReplacement(segment, "سلام");
        Assert.True(buffer.IsEmpty);
    }

    [Fact]
    public void Segment_IsNullForWhitespaceOnly()
    {
        var buffer = CreateWith("   ");
        Assert.Null(buffer.GetLastSegment(TextUnit.Word));
    }

    [Fact]
    public void Buffer_IsBounded()
    {
        var buffer = new TypingBuffer(32);
        buffer.SetContext(new IntPtr(1), 2);
        for (int i = 0; i < 100; i++) buffer.Append('a', Layout, 0x0409);
        Assert.Equal(32, buffer.Length);
    }

    [Fact]
    public void InputSequence_Advances()
    {
        var buffer = CreateWith("ab");
        long before = buffer.InputSequence;
        buffer.Append('c', Layout, 0x0409);
        Assert.True(buffer.InputSequence > before);
    }
}
