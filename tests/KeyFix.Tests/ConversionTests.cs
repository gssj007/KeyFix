using KeyFix.Core.Keyboard;
using KeyFix.Core.Models;

namespace KeyFix.Tests;

public class ConversionTests
{
    private static LayoutPair Pair => new(BuiltInLayouts.PersianStandard, BuiltInLayouts.EnglishUs);

    [Theory]
    [InlineData("sghl", "سلام")]
    [InlineData("hdk hglh", "این الما")]
    [InlineData("ugd hlhld", "علی امامی")]
    [InlineData("ipconfig /all", "هحزخدبهل /شمم")]
    [InlineData("Hello, world!", "آثممخ، صخقمی!")]
    public void EnglishToPersian_UsesPhysicalKeys(string english, string persian)
    {
        Assert.Equal(persian, Pair.ConvertEnglishToPersian(english));
    }

    [Theory]
    [InlineData("اثممخ", "hello")]
    [InlineData("شحمخسهف", "aplosit")] // the brief's example was illustrative; physical keys are authoritative
    [InlineData("هحزخدبهل /شمم", "ipconfig /all")]
    [InlineData("سقم", "srl")]
    [InlineData("آثممخ، صخقمی!", "Hello, world!")]
    public void PersianToEnglish_UsesPhysicalKeys(string persian, string english)
    {
        Assert.Equal(english, Pair.ConvertPersianToEnglish(persian));
    }

    [Fact]
    public void RoundTrip_LowercaseSentence()
    {
        const string text = "sghl hglh, hglh jhgl?";
        var fa = Pair.ConvertEnglishToPersian(text);
        var back = Pair.ConvertPersianToEnglish(fa);
        Assert.Equal(text, back);
    }

    [Fact]
    public void RoundTrip_CommandWithPunctuation()
    {
        const string text = "ipconfig /all";
        Assert.Equal(text, Pair.ConvertPersianToEnglish(Pair.ConvertEnglishToPersian(text)));
    }

    [Fact]
    public void DigitsAreNotConverted_ButPersianDigitsBecomeLatin()
    {
        Assert.Equal("شذز 123", Pair.ConvertEnglishToPersian("abc 123"));
        Assert.Equal("abc 123", Pair.ConvertPersianToEnglish("شذز ۱۲۳"));
    }

    [Fact]
    public void PersianPunctuation_IsMapped()
    {
        Assert.Equal("srl?", Pair.ConvertPersianToEnglish("سقم؟"));
        Assert.Equal("سلام؟", Pair.ConvertEnglishToPersian("sghl?"));
        Assert.Equal("سلام، دنیا", Pair.ConvertEnglishToPersian("sghl, nkdh"));
    }

    [Theory]
    [InlineData("sghl ]x,vd", "سلام چطوری")]
    [InlineData("d;", "یک")]
    [InlineData("fcv'", "بزرگ")]
    [InlineData("id]", "هیچ")]
    [InlineData("'d", "گی")]
    public void PersianLettersOnPunctuationKeys_AreReconstructed(string english, string persian)
    {
        Assert.Equal(persian, Pair.ConvertEnglishToPersian(english));
    }

    [Fact]
    public void MixedText_OnlyConvertsMatchingScript()
    {
        Assert.Equal("سلام اثممخ", Pair.ConvertEnglishToPersian("سلام hello"));
        Assert.Equal("hello sghl", Pair.ConvertPersianToEnglish("hello سلام"));
    }

    [Fact]
    public void ArabicLookalikes_AreHandled()
    {
        Assert.Equal(";jhf", Pair.ConvertPersianToEnglish("كتاب"));
    }

    [Fact]
    public void NewlinesAndTabs_ArePreserved()
    {
        Assert.Equal("شذز\nیثب\tسس", Pair.ConvertEnglishToPersian("abc\ndef\tss"));
    }

    [Fact]
    public void DirectionDetector_PureScripts()
    {
        Assert.Equal(LayoutDirection.EnglishToPersian, DirectionDetector.Detect("sghl").Direction);
        Assert.Equal(LayoutDirection.PersianToEnglish, DirectionDetector.Detect("اثممخ").Direction);
        Assert.False(DirectionDetector.Detect("hello سلام").CanConvert);
        Assert.Equal(LayoutDirection.Auto, DirectionDetector.Detect("123!").Direction);
    }

    [Fact]
    public void ConversionService_ResolvesAutomaticDirection()
    {
        var service = new LayoutConversionService();
        var result = service.Convert("sghl", LayoutDirection.Auto);
        Assert.True(result.Changed);
        Assert.Equal(LayoutDirection.EnglishToPersian, result.Direction);
        Assert.Equal("سلام", result.Converted);
    }

    [Fact]
    public void RealWindowsLayouts_ProduceTheSameLetters_WhenInstalled()
    {
        var provider = WindowsLayoutProvider.Create();
        var fa = provider.FindPersian();
        var en = provider.FindEnglish();
        if (fa is null || en is null) return; // layouts are optional on build agents

        var pair = new LayoutPair(fa, en);
        Assert.Equal("سلام", pair.ConvertEnglishToPersian("sghl"));
        Assert.Equal("hello", pair.ConvertPersianToEnglish("اثممخ"));
        Assert.Equal("هحزخدبهل /شمم", pair.ConvertEnglishToPersian("ipconfig /all"));
        Assert.Equal(' ', en.GetCharacter(0x39, false, false));
        Assert.Equal(' ', fa.GetCharacter(0x39, false, false));
    }
}
