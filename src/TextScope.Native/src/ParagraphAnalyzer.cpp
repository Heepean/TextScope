#include "ParagraphAnalyzer.h"

#include "UnicodeHelper.h"

#include <unicode/uchar.h>

namespace textscope {

namespace {

bool IsLineBreakAt(const icu::UnicodeString& text, int32_t index)
{
    UChar unit = text[index];
    return unit == u'\n' || unit == u'\r';
}

bool IsLineBlank(const icu::UnicodeString& text, int32_t start, int32_t end)
{
    for (int32_t i = start; i < end;)
    {
        UChar32 codePoint = 0;
        U16_NEXT(text.getBuffer(), i, end, codePoint);
        if (!UnicodeHelper::IsWhitespace(codePoint))
        {
            return false;
        }
    }
    return true;
}

} // namespace

LineAndParagraphCount ParagraphAnalyzer::Count(const icu::UnicodeString& text)
{
    LineAndParagraphCount result;
    const int32_t length = text.length();
    if (length == 0)
    {
        return result;
    }

    uint64_t lines = 0;
    uint64_t paragraphs = 0;
    bool insideParagraph = false;
    int32_t lineStart = 0;

    for (int32_t i = 0; i < length; ++i)
    {
        if (!IsLineBreakAt(text, i))
        {
            continue;
        }

        ++lines;
        if (!IsLineBlank(text, lineStart, i))
        {
            if (!insideParagraph)
            {
                ++paragraphs;
                insideParagraph = true;
            }
        }
        else
        {
            insideParagraph = false;
        }

        /* Treat CRLF as a single break. */
        if (text[i] == u'\r' && i + 1 < length && text[i + 1] == u'\n')
        {
            ++i;
        }
        lineStart = i + 1;
    }

    /* The trailing logical line (which may be empty). */
    ++lines;
    if (!IsLineBlank(text, lineStart, length))
    {
        if (!insideParagraph)
        {
            ++paragraphs;
        }
    }

    result.lines = lines;
    result.paragraphs = paragraphs;
    return result;
}

} // namespace textscope
