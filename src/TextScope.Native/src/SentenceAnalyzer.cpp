#include "SentenceAnalyzer.h"

#include "AnalysisTypes.h"
#include "TextTokenizer.h"

#include <unicode/brkiter.h>

#include <memory>

namespace textscope {

uint64_t SentenceAnalyzer::CountSentences(const icu::UnicodeString& text, const icu::Locale& locale)
{
    if (text.isEmpty())
    {
        return 0;
    }

    UErrorCode status = U_ZERO_ERROR;
    std::unique_ptr<icu::BreakIterator> iterator(icu::BreakIterator::createSentenceInstance(locale, status));
    if (U_FAILURE(status) || !iterator)
    {
        throw AnalysisException(StatusCode::InternalError, "ICU sentence break iterator is unavailable.");
    }

    iterator->setText(text);
    uint64_t count = 0;
    int32_t start = iterator->first();
    for (int32_t end = iterator->next(); end != icu::BreakIterator::DONE; start = end, end = iterator->next())
    {
        if (end <= start)
        {
            continue;
        }
        const icu::UnicodeString segment(text, start, end - start);
        if (TextTokenizer::ContainsLetterOrDigit(segment))
        {
            ++count;
        }
    }
    return count;
}

} // namespace textscope
