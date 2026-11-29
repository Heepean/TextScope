#include "AnalysisEngine.h"

#include "JsonSerializer.h"
#include "TextStatisticsCalculator.h"
#include "TextTokenizer.h"
#include "UnicodeHelper.h"
#include "WordFrequencyAnalyzer.h"

#include <unordered_set>

namespace textscope {

namespace {

bool StartsWithUtf8Bom(const uint8_t* data, uint64_t length)
{
    return length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF;
}

} // namespace

AnalysisResult AnalysisEngine::Analyze(const uint8_t* inputUtf8, uint64_t inputLength,
                                      const AnalysisOptions& options)
{
    if (inputUtf8 == nullptr && inputLength > 0)
    {
        throw AnalysisException(StatusCode::InvalidArgument, "Input buffer is null.");
    }
    if (inputLength > kMaxInputBytes)
    {
        throw AnalysisException(StatusCode::InputTooLarge,
                                "Input exceeds the 50 MiB analysis limit.");
    }

    uint64_t offset = 0;
    if (inputUtf8 != nullptr && StartsWithUtf8Bom(inputUtf8, inputLength))
    {
        offset = 3;
    }
    const uint8_t* payload = inputUtf8 == nullptr ? nullptr : inputUtf8 + offset;
    const uint64_t payloadLength = inputLength - offset;

    if (payload != nullptr && !UnicodeHelper::IsValidUtf8(payload, payloadLength))
    {
        throw AnalysisException(StatusCode::InvalidUtf8, "Input is not valid UTF-8.");
    }

    icu::UnicodeString text;
    if (!UnicodeHelper::FromUtf8(payload, payloadLength, text))
    {
        throw AnalysisException(StatusCode::InvalidUtf8, "Input is not valid UTF-8.");
    }

    const icu::Locale locale = TextTokenizer::ResolveLocale(options.locale);

    AnalysisResult result;
    result.statistics =
        TextStatisticsCalculator::Calculate(text, locale, options.readingSpeedWordsPerMinute);

    std::unordered_set<KeyString> stopWordKeys;
    if (options.excludeStopWords)
    {
        stopWordKeys = WordFrequencyAnalyzer::BuildStopWordKeys(options.stopWords);
    }

    WordFrequencyAnalyzer::Settings settings;
    settings.topCount = options.topCount;
    settings.minimumFrequency = options.minimumFrequency;
    settings.excludeStopWords = options.excludeStopWords;
    settings.stopWordKeys = &stopWordKeys;

    WordFrequencyAnalyzer::Outcome frequency = WordFrequencyAnalyzer::Analyze(text, locale, settings);
    result.frequencyDenominator = frequency.denominator;
    result.topWords = std::move(frequency.topWords);
    return result;
}

} // namespace textscope
