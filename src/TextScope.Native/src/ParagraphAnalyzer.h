#pragma once

#include <unicode/unistr.h>

#include <cstdint>

namespace textscope {

struct LineAndParagraphCount
{
    uint64_t lines = 0;
    uint64_t paragraphs = 0;
};

/*
 * Logical lines: CRLF and CR are normalised to a single line break.
 *   - empty text          -> 0 lines
 *   - "abc"               -> 1 line
 *   - "abc\n"             -> 2 lines (the trailing empty logical line counts)
 *   - "a\nb"              -> 2 lines
 *
 * Paragraphs: a paragraph is one or more consecutive non-blank lines; a blank line is a
 * line that is empty or contains only Unicode White_Space. Empty text -> 0 paragraphs.
 * Only CR, LF and CRLF are treated as line breaks (documented engine rule).
 */
class ParagraphAnalyzer
{
public:
    static LineAndParagraphCount Count(const icu::UnicodeString& text);
};

} // namespace textscope
