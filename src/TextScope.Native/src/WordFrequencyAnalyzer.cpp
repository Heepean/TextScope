#include "WordFrequencyAnalyzer.h"

#include "TextTokenizer.h"
#include "UnicodeHelper.h"

#include <algorithm>
#include <cmath>
#include <unordered_map>

namespace textscope {

namespace {

struct AccumulatedWord
{
    uint64_t count = 0;
    KeyString display;
};

double RoundTo(double value, int digits)
{
    const double factor = std::pow(10.0, digits);
    return std::round(value * factor) / factor;
}

} // namespace

KeyString WordFrequencyAnalyzer::MakeKey(const icu::UnicodeString& token)
{
    if (UnicodeHelper::IsAscii(token))
    {
        icu::UnicodeString lowered;
        UnicodeHelper::AsciiToLower(token, lowered);
        return ToKeyString(lowered);
    }

    icu::UnicodeString normalized;
    if (!UnicodeHelper::NormalizeWordKey(token, normalized))
    {
        return ToKeyString(token);
    }
    return ToKeyString(normalized);
}

std::unordered_set<KeyString> WordFrequencyAnalyzer::BuildStopWordKeys(
    const std::vector<icu::UnicodeString>& words)
{
    std::unordered_set<KeyString> keys;
    keys.reserve(words.size());
    for (const icu::UnicodeString& word : words)
    {
        if (word.isEmpty())
        {
            continue;
        }
        keys.insert(MakeKey(word));
    }
    return keys;
}

WordFrequencyAnalyzer::Outcome WordFrequencyAnalyzer::Analyze(const icu::UnicodeString& text,
                                                             const icu::Locale& locale,
                                                             const Settings& settings)
{
    Outcome outcome;
    std::unordered_map<KeyString, AccumulatedWord> counts;
    counts.reserve(1024);

    const std::unordered_set<KeyString>* stopWords =
        settings.excludeStopWords ? settings.stopWordKeys : nullptr;

    TextTokenizer::ForEachWord(text, locale,
                               [&](const icu::UnicodeString& token, int32_t /*start*/, int32_t /*length*/) {
                                   KeyString key = MakeKey(token);
                                   if (stopWords != nullptr && stopWords->find(key) != stopWords->end())
                                   {
                                       return;
                                   }
                                   ++outcome.denominator;
                                   auto found = counts.find(key);
                                   if (found == counts.end())
                                   {
                                       AccumulatedWord entry;
                                       entry.count = 1;
                                       entry.display = ToKeyString(token);
                                       counts.emplace(std::move(key), std::move(entry));
                                   }
                                   else
                                   {
                                       ++found->second.count;
                                   }
                               });

    struct RankedEntry
    {
        const KeyString* key;
        const AccumulatedWord* word;
    };

    std::vector<RankedEntry> ranked;
    ranked.reserve(counts.size());
    for (const auto& pair : counts)
    {
        if (pair.second.count < settings.minimumFrequency)
        {
            continue;
        }
        ranked.push_back(RankedEntry{ &pair.first, &pair.second });
    }

    std::sort(ranked.begin(), ranked.end(), [](const RankedEntry& left, const RankedEntry& right) {
        if (left.word->count != right.word->count)
        {
            return left.word->count > right.word->count;
        }
        return *left.key < *right.key;
    });

    if (settings.topCount > 0 && ranked.size() > static_cast<size_t>(settings.topCount))
    {
        ranked.resize(static_cast<size_t>(settings.topCount));
    }

    outcome.topWords.reserve(ranked.size());
    int32_t rank = 0;
    for (const RankedEntry& entry : ranked)
    {
        ++rank;
        WordFrequencyEntry word;
        word.displayWord = ToUnicodeString(entry.word->display);
        word.normalizedWord = ToUnicodeString(*entry.key);
        word.count = entry.word->count;
        word.percentage = outcome.denominator == 0
                              ? 0.0
                              : RoundTo(static_cast<double>(entry.word->count) * 100.0 /
                                            static_cast<double>(outcome.denominator),
                                        4);
        word.rank = rank;
        outcome.topWords.push_back(std::move(word));
    }

    return outcome;
}

} // namespace textscope
