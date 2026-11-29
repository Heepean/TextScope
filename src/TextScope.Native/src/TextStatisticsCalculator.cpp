#include "TextStatisticsCalculator.h"

#include "ParagraphAnalyzer.h"
#include "SentenceAnalyzer.h"
#include "TextTokenizer.h"
#include "UnicodeHelper.h"

#include <cmath>

namespace textscope {

TextStatistics TextStatisticsCalculator::Calculate(const icu::UnicodeString& text,
                                                 const icu::Locale& locale,
                                                 int32_t readingSpeedWordsPerMinute)
{
    TextStatistics statistics;
    if (text.isEmpty())
    {
        return statistics;
    }

    const int32_t length = text.length();
    uint64_t characters = 0;
    uint64_t charactersWithoutWhitespace = 0;
    for (int32_t i = 0; i < length;)
    {
        UChar32 codePoint = 0;
        U16_NEXT(text.getBuffer(), i, length, codePoint);
        ++characters;
        if (!UnicodeHelper::IsWhitespace(codePoint))
        {
            ++charactersWithoutWhitespace;
        }
    }

    uint64_t words = 0;
    uint64_t wordScalars = 0;
    TextTokenizer::ForEachWord(text, locale,
                               [&](const icu::UnicodeString& token, int32_t /*start*/, int32_t /*length*/) {
                                   ++words;
                                   wordScalars += UnicodeHelper::CountScalarValues(token);
                               });

    const LineAndParagraphCount lineInfo = ParagraphAnalyzer::Count(text);

    statistics.characters = characters;
    statistics.charactersWithoutWhitespace = charactersWithoutWhitespace;
    statistics.words = words;
    statistics.lines = lineInfo.lines;
    statistics.paragraphs = lineInfo.paragraphs;
    statistics.sentencesEstimate = SentenceAnalyzer::CountSentences(text, locale);
    statistics.averageWordLength =
        words == 0 ? 0.0 : std::round(static_cast<double>(wordScalars) * 10000.0 /
                                      static_cast<double>(words)) /
                              10000.0;

    if (words > 0 && readingSpeedWordsPerMinute > 0)
    {
        const double minutes = static_cast<double>(words) / static_cast<double>(readingSpeedWordsPerMinute);
        uint64_t rounded = static_cast<uint64_t>(std::ceil(minutes));
        if (rounded < 1)
        {
            rounded = 1;
        }
        statistics.readingTimeMinutes = rounded;
    }

    return statistics;
}

} // namespace textscope
