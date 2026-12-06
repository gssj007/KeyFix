using KeyFix.Core.Dictionaries;
using KeyFix.Core.Detection;
using KeyFix.Core.Keyboard;
using KeyFix.Core.Models;

namespace KeyFix.Tests;

public class DetectionTests
{
    private static readonly LayoutPair Pair = new(BuiltInLayouts.PersianStandard, BuiltInLayouts.EnglishUs);
    private static readonly DictionaryStore Store = CreateStore();

    private static DictionaryStore CreateStore()
    {
        var store = new DictionaryStore();
        store.EnsureLoaded();
        return store;
    }

    [Fact]
    public void Dictionary_LoadsBothLanguages()
    {
        Assert.True(Store.IsLoaded);
        Assert.True(Store.English.Count > 15000);
        Assert.True(Store.Persian.Count > 15000);
        Assert.True(Store.English.Score("hello") > 0.6);
        Assert.True(Store.Persian.Score("سلام") > 0.6);
        Assert.Equal(0, Store.English.Score("zzzzqqqq"));
        Assert.True(Store.English.IsTechnical("ipconfig"));
    }

    [Fact]
    public void SuggestsEnglishTypedWithPersianLayout()
    {
        var analyzer = new AutoFixAnalyzer(Pair, Store);
        var result = analyzer.Analyze("اثممخ", LanguageKind.Persian);
        Assert.NotNull(result);
        Assert.Equal("hello", result!.CorrectedCore);
        Assert.Equal(LayoutDirection.PersianToEnglish, result.Direction);
        Assert.True(result.Confidence >= 0.85);
    }

    [Fact]
    public void SuggestsPersianTypedWithEnglishLayout()
    {
        var analyzer = new AutoFixAnalyzer(Pair, Store);
        var result = analyzer.Analyze("sghl", LanguageKind.English);
        Assert.NotNull(result);
        Assert.Equal("سلام", result!.CorrectedCore);
        Assert.Equal(LayoutDirection.EnglishToPersian, result.Direction);
        Assert.True(result.Confidence >= 0.85);
    }

    [Fact]
    public void AlreadyValidWords_AreNotSuggested()
    {
        var analyzer = new AutoFixAnalyzer(Pair, Store);
        Assert.Null(analyzer.Analyze("hello", LanguageKind.English));
        Assert.Null(analyzer.Analyze("سلام", LanguageKind.Persian));
        Assert.Null(analyzer.Analyze("world", LanguageKind.English));
    }

    [Theory]
    [InlineData("sghl", LanguageKind.Persian)]
    [InlineData("اثممخ", LanguageKind.English)]
    public void LayoutMismatch_IsIgnored(string token, LanguageKind oppositeLayout)
    {
        var analyzer = new AutoFixAnalyzer(Pair, Store);
        // Text whose script does not match the active layout is pasted/foreign text; leave it alone.
        Assert.Null(analyzer.Analyze(token, oppositeLayout));
    }

    [Theory]
    [InlineData("ipconfig")]
    [InlineData("http")]
    [InlineData("api")]
    [InlineData("C:\\temp")]
    [InlineData("user@example.com")]
    [InlineData("abc123")]
    [InlineData("a-b-c")]
    [InlineData("شسج123")]
    [InlineData("123")]
    [InlineData("ا")]
    [InlineData("خخخخ")]
    [InlineData("از")]
    public void UnsafeTokens_AreNeverSuggested(string token)
    {
        var analyzer = new AutoFixAnalyzer(Pair, Store);
        Assert.Null(analyzer.Analyze(token, LanguageKind.English));
        Assert.Null(analyzer.Analyze(token, LanguageKind.Persian));
    }

    [Fact]
    public void IgnoredWords_AreRespected()
    {
        var analyzer = new AutoFixAnalyzer(Pair, Store);
        Assert.NotNull(analyzer.Analyze("sghl", LanguageKind.English));
        Assert.Null(analyzer.Analyze("sghl", LanguageKind.English, new[] { "sghl" }));
    }

    [Fact]
    public void ConfidenceThreshold_IsUsable()
    {
        var analyzer = new AutoFixAnalyzer(Pair, Store);
        var result = analyzer.Analyze("sghl", LanguageKind.English);
        Assert.NotNull(result);
        Assert.False(result!.IsHighConfidence(0.999));
        Assert.True(result.IsHighConfidence(0.8));
    }

    [Fact]
    public void MixedScriptWord_IsRejected()
    {
        var analyzer = new AutoFixAnalyzer(Pair, Store);
        Assert.Null(analyzer.Analyze("sghل", LanguageKind.English));
    }
}
