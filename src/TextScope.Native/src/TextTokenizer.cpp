#include "TextTokenizer.h"

#include "UnicodeHelper.h"

#include <unicode/brkiter.h>
#include <unicode/uchar.h>

#include <memory>

namespace textscope {

icu::Locale TextTokenizer::ResolveLocale(const std::string& languageTag)
{
    UErrorCode status = U_ZERO_ERROR;
    if (languageTag.empty() || languageTag == "und")
    {
        return icu::Locale::getRoot();
    }
    icu::Locale locale = icu::Locale::forLanguageTag(languageTag.c_str(), status);
    if (U_FAILURE(status))
    {
        throw AnalysisException(StatusCode::InvalidOptions,
                                "Unsupported locale: " + languageTag);
    }
    return locale;
}

bool TextTokenizer::ContainsLetterOrDigit(const icu::UnicodeString& segment)
{
    const int32_t length = segment.length();
    for (int32_t i = 0; i < length;)
    {
        UChar32 codePoint = 0;
        U16_NEXT(segment.getBuffer(), i, length, codePoint);
        if (UnicodeHelper::IsLetterOrDigit(codePoint))
        {
            return true;
        }
    }
    return false;
}

void TextTokenizer::ForEachWord(const icu::UnicodeString& text, const icu::Locale& locale,
                                const TokenCallback& callback)
{
    UErrorCode status = U_ZERO_ERROR;
    std::unique_ptr<icu::BreakIterator> iterator(icu::BreakIterator::createWordInstance(locale, status));
    if (U_FAILURE(status) || !iterator)
    {
        throw AnalysisException(StatusCode::InternalError, "ICU word break iterator is unavailable.");
    }

    iterator->setText(text);
    int32_t start = iterator->first();
    for (int32_t end = iterator->next(); end != icu::BreakIterator::DONE; start = end, end = iterator->next())
    {
        if (end <= start)
        {
            continue;
        }
        icu::UnicodeString segment(text, start, end - start);
        if (!ContainsLetterOrDigit(segment))
        {
            continue;
        }
        callback(segment, start, end - start);
    }
}

} // namespace textscope
