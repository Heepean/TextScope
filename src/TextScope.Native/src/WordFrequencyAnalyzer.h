#pragma once

#include "AnalysisTypes.h"

#include <unicode/locid.h>
#include <unicode/unistr.h>

#include <cstdint>
#include <unordered_set>
#include <vector>

namespace textscope {

/*
 * Frequency rules (identical to the documented engine contract):
 *   - the normalised key is NFC -> full case folding -> NFC; diacritics are preserved;
 *   - the display form is the first surface spelling seen for that key;
 *   - ordering: count descending, then normalised key ascending (UTF-16 code unit order);
 *   - rank is the 1-based position in that ordering;
 *   - percentage = count / denominator * 100, denominator = all tokens after stop word
 *     filtering, 0 when the denominator is 0;
 *   - minimumFrequency filters entries out of the table but never changes the denominator.
 */
class WordFrequencyAnalyzer
{
public:
    struct Settings
    {
        int32_t topCount = kDefaultTopCount;
        uint32_t minimumFrequency = 1;
        bool excludeStopWords = false;
        const std::unordered_set<KeyString>* stopWordKeys = nullptr;
    };

    struct Outcome
    {
        uint64_t denominator = 0;
        std::vector<WordFrequencyEntry> topWords;
    };

    static Outcome Analyze(const icu::UnicodeString& text, const icu::Locale& locale,
                          const Settings& settings);

    /* Normalisation pipeline used for tokens and for stop word keys. */
    static KeyString MakeKey(const icu::UnicodeString& token);

    /* Builds the stop word key set from raw user supplied forms. */
    static std::unordered_set<KeyString> BuildStopWordKeys(const std::vector<icu::UnicodeString>& words);
};

} // namespace textscope
