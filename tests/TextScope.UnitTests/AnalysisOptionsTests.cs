using TextScope.Core;
using TextScope.Core.Enums;
using TextScope.Core.Models;
using Xunit;

namespace TextScope.UnitTests;

public sealed class AnalysisOptionsTests
{
    [Fact]
    public void Defaults_MatchTheDocumentedContract()
    {
        var options = AnalysisOptions.Default;

        Assert.Equal(AnalysisRules.DefaultTopCount, options.TopCount);
        Assert.Equal(AnalysisRules.DefaultMinimumFrequency, options.MinimumFrequency);
        Assert.Equal(AnalysisRules.DefaultReadingSpeed, options.ReadingSpeedWordsPerMinute);
        Assert.False(options.ExcludeStopWords);
        Assert.Equal(StopWordLanguage.None, options.StopWordLanguage);
        Assert.Equal(AnalysisRules.DefaultLocale, options.Locale);
        Assert.Empty(options.StopWords);
    }

    [Theory]
    [InlineData(4, AnalysisRules.MinTopCount)]
    [InlineData(0, AnalysisRules.MinTopCount)]
    [InlineData(101, AnalysisRules.MaxTopCount)]
    [InlineData(1000, AnalysisRules.MaxTopCount)]
    public void Clamp_KeepsTopCountInRange(int input, int expected)
    {
        var options = AnalysisOptions.Default with { TopCount = input };
        Assert.Equal(expected, options.Clamp().TopCount);
    }

    [Theory]
    [InlineData(10, AnalysisRules.MinReadingSpeed)]
    [InlineData(5000, AnalysisRules.MaxReadingSpeed)]
    public void Clamp_KeepsReadingSpeedInRange(int input, int expected)
    {
        var options = AnalysisOptions.Default with { ReadingSpeedWordsPerMinute = input };
        Assert.Equal(expected, options.Clamp().ReadingSpeedWordsPerMinute);
    }

    [Fact]
    public void Clamp_ReplacesEmptyLocale()
    {
        var options = AnalysisOptions.Default with { Locale = "  " };
        Assert.Equal(AnalysisRules.DefaultLocale, options.Clamp().Locale);
    }

    [Fact]
    public void Validate_RejectsOutOfRangeValues()
    {
        var options = new AnalysisOptions
        {
            TopCount = 1,
            MinimumFrequency = 0,
            ReadingSpeedWordsPerMinute = 10,
            Locale = string.Empty
        };

        Assert.False(options.TryValidate(out var errors));
        Assert.Equal(4, errors.Count);
    }

    [Fact]
    public void Validate_AcceptsBoundaryValues()
    {
        var options = new AnalysisOptions
        {
            TopCount = AnalysisRules.MinTopCount,
            MinimumFrequency = AnalysisRules.MaxMinimumFrequency,
            ReadingSpeedWordsPerMinute = AnalysisRules.MaxReadingSpeed,
            Locale = "uk-UA"
        };

        Assert.True(options.TryValidate(out var errors));
        Assert.Empty(errors);
    }

    [Fact]
    public void ToPersistable_DropsResolvedStopWords()
    {
        var options = AnalysisOptions.Default with { StopWords = new[] { "the", "and" } };
        Assert.Empty(options.ToPersistable().StopWords);
        Assert.Equal(2, options.StopWords.Count);
    }

    [Fact]
    public void AppSettings_SanitizeClampsEveryValue()
    {
        var settings = new AppSettings
        {
            FontSize = 100,
            TopCount = 500,
            ReadingSpeedWordsPerMinute = 5,
            MinimumFrequency = -3,
            Locale = new string('x', 100),
            Theme = (AppTheme)42
        }.Sanitize();

        Assert.Equal(AnalysisRules.MaxFontSize, settings.FontSize);
        Assert.Equal(AnalysisRules.MaxTopCount, settings.TopCount);
        Assert.Equal(AnalysisRules.MinReadingSpeed, settings.ReadingSpeedWordsPerMinute);
        Assert.Equal(AnalysisRules.MinMinimumFrequency, settings.MinimumFrequency);
        Assert.Equal(AnalysisRules.DefaultLocale, settings.Locale);
        Assert.Equal(AppTheme.Light, settings.Theme);
        Assert.Equal(AnalysisRules.SettingsSchemaVersion, settings.SchemaVersion);
    }

    [Fact]
    public void StopWordLanguageCodes_RoundTrip()
    {
        foreach (var language in StopWordLanguages.All)
        {
            var code = StopWordLanguages.ToCode(language);
            Assert.Equal(language, StopWordLanguages.FromCode(code));
        }

        Assert.Equal("none", StopWordLanguages.ToCode(StopWordLanguage.None));
        Assert.Equal(StopWordLanguage.None, StopWordLanguages.FromCode("xx"));
    }
}
