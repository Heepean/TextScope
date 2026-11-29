#pragma once

#include "AnalysisTypes.h"

#include <unicode/locid.h>
#include <unicode/unistr.h>

#include <functional>

namespace textscope {

/*
 * Word tokens come from the ICU word break iterator (dictionary based for Thai, CJK
 * and friends). A segment is a word when it contains at least one code point that is
 * Unicode Alphabetic or a decimal digit. Pure punctuation / whitespace segments are
 * never words, and the same rule is used for the statistics and for the frequency
 * table so that both numbers always agree.
 */
class TextTokenizer
{
public:
    using TokenCallback = std::function<void(const icu::UnicodeString& token, int32_t start, int32_t length)>;

    /* Resolves a BCP-47 / ICU locale tag; "und" and "" both map to the root locale. */
    static icu::Locale ResolveLocale(const std::string& languageTag);

    static bool ContainsLetterOrDigit(const icu::UnicodeString& segment);

    /* Invokes callback for every word segment, in text order. */
    static void ForEachWord(const icu::UnicodeString& text, const icu::Locale& locale,
                            const TokenCallback& callback);
};

} // namespace textscope
