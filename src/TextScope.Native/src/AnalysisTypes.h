#pragma once

#include <unicode/unistr.h>

#include <cstdint>
#include <string>
#include <vector>

namespace textscope {

/* Portable key type: a string of UTF-16 code units, whatever UChar maps to. */
using KeyString = std::basic_string<UChar>;

inline icu::UnicodeString ToUnicodeString(const KeyString& value)
{
    icu::UnicodeString result;
    if (!value.empty())
    {
        result.setTo(value.data(), 0, static_cast<int32_t>(value.size()));
    }
    return result;
}

inline KeyString ToKeyString(const icu::UnicodeString& value)
{
    return KeyString(value.getBuffer(), static_cast<size_t>(value.length()));
}

/* Engine identity. */
constexpr const char* kEngineName = "TextScope.Native";
constexpr const char* kEngineVersion = "1.0.0";
constexpr uint32_t kSchemaVersion = 1u;

/* Option ranges — kept identical to the C# and UI validation rules. */
constexpr int32_t kMinTopCount = 5;
constexpr int32_t kMaxTopCount = 100;
constexpr int32_t kDefaultTopCount = 20;
constexpr uint32_t kMaxMinimumFrequency = 1000000u;
constexpr int32_t kMinReadingSpeed = 50;
constexpr int32_t kMaxReadingSpeed = 1000;
constexpr int32_t kDefaultReadingSpeed = 200;
constexpr uint64_t kMaxInputBytes = 52428800ull;
constexpr size_t kMaxLocaleLength = 64;
constexpr size_t kMaxStopWords = 20000;

/* Mirrors the TsStatusCode enum in the C ABI. */
enum class StatusCode : int32_t
{
    Ok = 0,
    InvalidArgument = 1,
    InvalidUtf8 = 2,
    InputTooLarge = 3,
    InvalidOptions = 4,
    InternalError = 5,
    OutOfMemory = 6
};

/* Allowed stop word language packs. "none" disables language selection. */
bool IsSupportedStopWordLanguage(const std::string& code);

struct AnalysisOptions
{
    int32_t topCount = kDefaultTopCount;
    uint32_t minimumFrequency = 1;
    bool excludeStopWords = false;
    std::string stopWordLanguage = "none";
    std::vector<icu::UnicodeString> stopWords; /* raw forms, normalised by the analyser */
    int32_t readingSpeedWordsPerMinute = kDefaultReadingSpeed;
    std::string locale = "und";
};

struct TextStatistics
{
    uint64_t characters = 0;
    uint64_t charactersWithoutWhitespace = 0;
    uint64_t words = 0;
    uint64_t lines = 0;
    uint64_t paragraphs = 0;
    uint64_t sentencesEstimate = 0;
    double averageWordLength = 0.0;
    uint64_t readingTimeMinutes = 0;
};

struct WordFrequencyEntry
{
    icu::UnicodeString displayWord;
    icu::UnicodeString normalizedWord;
    uint64_t count = 0;
    double percentage = 0.0;
    int32_t rank = 0;
};

struct AnalysisResult
{
    TextStatistics statistics;
    uint64_t frequencyDenominator = 0;
    std::vector<WordFrequencyEntry> topWords;
};

/* Typed failure used inside the engine; converted to a status code at the ABI edge. */
class AnalysisException
{
public:
    AnalysisException(StatusCode code, std::string message)
        : code_(code), message_(std::move(message))
    {
    }

    StatusCode code() const noexcept { return code_; }
    const std::string& message() const noexcept { return message_; }

private:
    StatusCode code_;
    std::string message_;
};

} // namespace textscope
