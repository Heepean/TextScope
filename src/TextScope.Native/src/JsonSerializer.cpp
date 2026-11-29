#include "JsonSerializer.h"

#include "TextScopeApi.h"
#include "TextTokenizer.h"
#include "UnicodeHelper.h"

#include <nlohmann/json.hpp>
#include <unicode/uversion.h>

#include <limits>

namespace textscope {

namespace {

using json = nlohmann::json;

constexpr size_t kMaxStopWordLengthUtf8 = 512;
constexpr size_t kMaxStopWordScalars = 128;

[[noreturn]] void FailInvalidOptions(const std::string& message)
{
    throw AnalysisException(StatusCode::InvalidOptions, message);
}

int64_t ReadInteger(const json& document, const char* key, int64_t minimum, int64_t maximum,
                    int64_t fallback)
{
    const auto found = document.find(key);
    if (found == document.end() || found->is_null())
    {
        return fallback;
    }

    int64_t value = 0;
    if (found->is_number_unsigned())
    {
        const uint64_t raw = found->get<uint64_t>();
        if (raw > static_cast<uint64_t>(std::numeric_limits<int64_t>::max()))
        {
            FailInvalidOptions(std::string("Option '") + key + "' is out of range.");
        }
        value = static_cast<int64_t>(raw);
    }
    else if (found->is_number_integer())
    {
        value = found->get<int64_t>();
    }
    else
    {
        FailInvalidOptions(std::string("Option '") + key + "' must be an integer.");
    }

    if (value < minimum || value > maximum)
    {
        FailInvalidOptions(std::string("Option '") + key + "' is outside the allowed range.");
    }
    return value;
}

bool ReadBoolean(const json& document, const char* key, bool fallback)
{
    const auto found = document.find(key);
    if (found == document.end() || found->is_null())
    {
        return fallback;
    }
    if (!found->is_boolean())
    {
        FailInvalidOptions(std::string("Option '") + key + "' must be a boolean.");
    }
    return found->get<bool>();
}

std::string ReadString(const json& document, const char* key, const std::string& fallback)
{
    const auto found = document.find(key);
    if (found == document.end() || found->is_null())
    {
        return fallback;
    }
    if (!found->is_string())
    {
        FailInvalidOptions(std::string("Option '") + key + "' must be a string.");
    }
    return found->get<std::string>();
}

void ValidateLocaleTag(const std::string& tag)
{
    if (tag.size() > kMaxLocaleLength)
    {
        FailInvalidOptions("Option 'locale' is too long.");
    }
    for (char character : tag)
    {
        const unsigned char value = static_cast<unsigned char>(character);
        const bool allowed = (value >= 'a' && value <= 'z') || (value >= 'A' && value <= 'Z') ||
                             (value >= '0' && value <= '9') || value == '-' || value == '_';
        if (!allowed)
        {
            FailInvalidOptions("Option 'locale' contains unsupported characters.");
        }
    }
    /* Resolving throws TS_INVALID_OPTIONS when ICU rejects the tag. */
    TextTokenizer::ResolveLocale(tag);
}

void ReadStopWords(const json& document, AnalysisOptions& options)
{
    const auto found = document.find("stopWords");
    if (found == document.end() || found->is_null())
    {
        return;
    }
    if (!found->is_array())
    {
        FailInvalidOptions("Option 'stopWords' must be an array of strings.");
    }
    if (found->size() > kMaxStopWords)
    {
        FailInvalidOptions("Option 'stopWords' contains too many entries.");
    }

    options.stopWords.reserve(found->size());
    for (const json& entry : *found)
    {
        if (!entry.is_string())
        {
            FailInvalidOptions("Every 'stopWords' entry must be a string.");
        }
        const std::string raw = entry.get<std::string>();
        if (raw.empty())
        {
            continue;
        }
        if (raw.size() > kMaxStopWordLengthUtf8)
        {
            FailInvalidOptions("A 'stopWords' entry is too long.");
        }

        icu::UnicodeString word;
        if (!UnicodeHelper::FromUtf8(reinterpret_cast<const uint8_t*>(raw.data()), raw.size(), word))
        {
            FailInvalidOptions("A 'stopWords' entry is not valid UTF-8.");
        }
        if (UnicodeHelper::CountScalarValues(word) > kMaxStopWordScalars)
        {
            FailInvalidOptions("A 'stopWords' entry is too long.");
        }
        options.stopWords.push_back(word);
    }
}

} // namespace

bool IsSupportedStopWordLanguage(const std::string& code)
{
    return code == "none" || code == "en" || code == "uk" || code == "ru" || code == "de" ||
           code == "fr" || code == "es";
}

const char* JsonSerializer::StatusCodeName(StatusCode code)
{
    switch (code)
    {
    case StatusCode::Ok:
        return "OK";
    case StatusCode::InvalidArgument:
        return "INVALID_ARGUMENT";
    case StatusCode::InvalidUtf8:
        return "INVALID_UTF8";
    case StatusCode::InputTooLarge:
        return "INPUT_TOO_LARGE";
    case StatusCode::InvalidOptions:
        return "INVALID_OPTIONS";
    case StatusCode::InternalError:
        return "INTERNAL_ERROR";
    case StatusCode::OutOfMemory:
        return "OUT_OF_MEMORY";
    }
    return "INTERNAL_ERROR";
}

AnalysisOptions JsonSerializer::ParseOptions(const uint8_t* data, uint64_t length)
{
    AnalysisOptions options;
    if (data == nullptr || length == 0)
    {
        return options;
    }

    json document;
    try
    {
        document = json::parse(data, data + length, nullptr, false);
    }
    catch (const json::exception& error)
    {
        FailInvalidOptions(std::string("Malformed options JSON: ") + error.what());
    }

    if (document.is_discarded())
    {
        FailInvalidOptions("Malformed options JSON.");
    }
    if (!document.is_object())
    {
        FailInvalidOptions("Options JSON must be an object.");
    }

    const int64_t schemaVersion = ReadInteger(document, "schemaVersion", 1, 1, 1);
    (void)schemaVersion;

    options.topCount = static_cast<int32_t>(
        ReadInteger(document, "topCount", kMinTopCount, kMaxTopCount, kDefaultTopCount));
    options.minimumFrequency = static_cast<uint32_t>(
        ReadInteger(document, "minimumFrequency", 1, static_cast<int64_t>(kMaxMinimumFrequency), 1));
    options.excludeStopWords = ReadBoolean(document, "excludeStopWords", false);
    options.stopWordLanguage = ReadString(document, "stopWordLanguage", "none");
    if (!IsSupportedStopWordLanguage(options.stopWordLanguage))
    {
        FailInvalidOptions("Unsupported 'stopWordLanguage'.");
    }
    options.readingSpeedWordsPerMinute = static_cast<int32_t>(
        ReadInteger(document, "readingSpeedWordsPerMinute", kMinReadingSpeed, kMaxReadingSpeed,
                    kDefaultReadingSpeed));
    options.locale = ReadString(document, "locale", "und");
    ValidateLocaleTag(options.locale);
    ReadStopWords(document, options);

    return options;
}

std::string JsonSerializer::SerializeResult(const AnalysisResult& result)
{
    json document;
    document["schemaVersion"] = kSchemaVersion;
    document["success"] = true;

    json statistics;
    statistics["characters"] = result.statistics.characters;
    statistics["charactersWithoutWhitespace"] = result.statistics.charactersWithoutWhitespace;
    statistics["words"] = result.statistics.words;
    statistics["lines"] = result.statistics.lines;
    statistics["paragraphs"] = result.statistics.paragraphs;
    statistics["sentencesEstimate"] = result.statistics.sentencesEstimate;
    statistics["averageWordLength"] = result.statistics.averageWordLength;
    statistics["readingTimeMinutes"] = result.statistics.readingTimeMinutes;
    document["statistics"] = statistics;

    document["frequencyDenominator"] = result.frequencyDenominator;

    json words = json::array();
    for (const WordFrequencyEntry& word : result.topWords)
    {
        json entry;
        entry["word"] = UnicodeHelper::ToUtf8(word.displayWord);
        entry["normalizedWord"] = UnicodeHelper::ToUtf8(word.normalizedWord);
        entry["count"] = word.count;
        entry["percentage"] = word.percentage;
        entry["rank"] = word.rank;
        words.push_back(std::move(entry));
    }
    document["topWords"] = std::move(words);

    json engine;
    engine["name"] = kEngineName;
    engine["version"] = kEngineVersion;
    engine["apiVersion"] = TS_API_VERSION;
    engine["unicodeLibrary"] = "ICU";
    engine["unicodeVersion"] = U_ICU_VERSION;
    document["engine"] = std::move(engine);

    return document.dump();
}

std::string JsonSerializer::SerializeError(StatusCode code, const std::string& message)
{
    json document;
    document["schemaVersion"] = kSchemaVersion;
    document["success"] = false;
    json error;
    error["code"] = StatusCodeName(code);
    error["message"] = message;
    document["error"] = std::move(error);
    return document.dump();
}

std::string JsonSerializer::SerializeEngineInfo()
{
    json document;
    document["name"] = kEngineName;
    document["version"] = kEngineVersion;
    document["apiVersion"] = TS_API_VERSION;
    document["unicodeLibrary"] = "ICU";
    document["unicodeVersion"] = U_ICU_VERSION;
    return document.dump();
}

} // namespace textscope
