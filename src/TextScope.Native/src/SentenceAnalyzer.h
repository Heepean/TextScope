#pragma once

#include <unicode/locid.h>
#include <unicode/unistr.h>

#include <cstdint>

namespace textscope {

/*
 * Sentence count is an estimate produced by the ICU sentence break iterator. A segment
 * counts when it is not empty and contains at least one letter or digit, which keeps
 * trailing whitespace-only segments out of the result. Abbreviations, URLs and unusual
 * punctuation are handled exactly as ICU handles them — the value is documented as an
 * approximation in the UI and the reports.
 */
class SentenceAnalyzer
{
public:
    static uint64_t CountSentences(const icu::UnicodeString& text, const icu::Locale& locale);
};

} // namespace textscope
