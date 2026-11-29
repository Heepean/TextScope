#pragma once

#include <unicode/unistr.h>

#include <cstdint>
#include <string>

namespace textscope {

/*
 * Thin, stateless wrapper around the ICU facilities the engine relies on.
 * Everything here is thread-safe: ICU itself is thread-safe for these APIs as long
 * as no mutable object is shared between threads, and this class keeps no state.
 */
class UnicodeHelper
{
public:
    /* Strict UTF-8 well-formedness check (no overlong forms, no surrogates, <= U+10FFFF). */
    static bool IsValidUtf8(const uint8_t* data, uint64_t length);

    /* Decodes validated UTF-8. Returns false when ICU reports a conversion failure. */
    static bool FromUtf8(const uint8_t* data, uint64_t length, icu::UnicodeString& out);

    /* UTF-8 encoding of a UnicodeString. */
    static std::string ToUtf8(const icu::UnicodeString& value);

    /* Code point count (Unicode scalar values), never UTF-16 code units. */
    static uint64_t CountScalarValues(const icu::UnicodeString& value);

    /* Unicode White_Space property. */
    static bool IsWhitespace(UChar32 codePoint);

    /* Unicode Alphabetic or decimal digit. */
    static bool IsLetterOrDigit(UChar32 codePoint);

    /* Canonical composition (NFC). */
    static bool NormalizeNfc(const icu::UnicodeString& input, icu::UnicodeString& output);

    /* Full Unicode case folding. */
    static bool FoldCase(const icu::UnicodeString& input, icu::UnicodeString& output);

    /*
     * Frequency/search key: NFC -> full case folding -> NFC.
     * Diacritics are preserved on purpose: "cafe" and "café" stay distinct words.
     */
    static bool NormalizeWordKey(const icu::UnicodeString& input, icu::UnicodeString& output);

    /* True when every code unit is ASCII (fast path decision helper). */
    static bool IsAscii(const icu::UnicodeString& value);

    /* ASCII-only lower casing (only valid when IsAscii returned true). */
    static void AsciiToLower(const icu::UnicodeString& input, icu::UnicodeString& output);

private:
    static bool IsContinuationByte(uint8_t value);
};

} // namespace textscope
