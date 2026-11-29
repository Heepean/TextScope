#pragma once

#include "AnalysisTypes.h"

#include <unicode/locid.h>
#include <unicode/unistr.h>

#include <cstdint>

namespace textscope {

/*
 * All statistics are computed on the full document text.
 *   characters                  Unicode scalar values (surrogate pairs count once)
 *   charactersWithoutWhitespace scalar values that are not Unicode White_Space
 *   words                       ICU word segments containing a letter or digit
 *   lines / paragraphs          see ParagraphAnalyzer
 *   sentencesEstimate           see SentenceAnalyzer
 *   averageWordLength           scalar values inside counted words / words, 0 without words
 *   readingTimeMinutes          0 for 0 words, otherwise ceil(words / wpm), minimum 1
 */
class TextStatisticsCalculator
{
public:
    static TextStatistics Calculate(const icu::UnicodeString& text, const icu::Locale& locale,
                                   int32_t readingSpeedWordsPerMinute);
};

} // namespace textscope
