/*
 * TextScope.NativeTests — native unit and ABI tests.
 *
 * The suite compiles the engine sources directly (so internal classes can be tested) and
 * links against the import library of the real TextScope.Native.dll, so every ABI level
 * test goes through the exported cdecl entry points of the shipped binary.
 */
#include "AnalysisTypes.h"
#include "JsonSerializer.h"
#include "ParagraphAnalyzer.h"
#include "TextScopeApi.h"
#include "TextTokenizer.h"
#include "UnicodeHelper.h"

#include <nlohmann/json.hpp>

#include <unicode/unistr.h>

#include <atomic>
#include <chrono>
#include <cmath>
#include <cstdint>
#include <iostream>
#include <string>
#include <thread>
#include <vector>

namespace {

using json = nlohmann::json;

int g_checks = 0;
int g_failures = 0;
std::string g_currentSection;

void Section(const std::string& name)
{
    g_currentSection = name;
    std::cout << "\n== " << name << " ==\n";
}

void Fail(const std::string& message, int line)
{
    ++g_failures;
    std::cout << "  FAIL [" << g_currentSection << ":" << line << "] " << message << "\n";
}

void CheckTrue(bool condition, const char* expression, int line)
{
    ++g_checks;
    if (!condition)
    {
        Fail(std::string("expected true: ") + expression, line);
    }
}

template <typename TExpected, typename TActual>
void CheckEqual(const TExpected& expected, const TActual& actual, const char* expression, int line)
{
    ++g_checks;
    if (!(expected == actual))
    {
        std::cout << "  FAIL [" << g_currentSection << ":" << line << "] " << expression
                  << " expected=" << expected << " actual=" << actual << "\n";
        ++g_failures;
    }
}

void CheckEqualDouble(double expected, double actual, double tolerance, const char* expression, int line)
{
    ++g_checks;
    if (std::fabs(expected - actual) > tolerance)
    {
        std::cout << "  FAIL [" << g_currentSection << ":" << line << "] " << expression
                  << " expected=" << expected << " actual=" << actual << "\n";
        ++g_failures;
    }
}

#define TS_CHECK(expr) CheckTrue((expr), #expr, __LINE__)
#define TS_EQ(expected, actual) CheckEqual((expected), (actual), #actual, __LINE__)
#define TS_EQ_D(expected, actual, tol) CheckEqualDouble((expected), (actual), (tol), #actual, __LINE__)

const char* kDefaultOptions =
    R"({"schemaVersion":1,"topCount":20,"minimumFrequency":1,"excludeStopWords":false,)"
    R"("stopWordLanguage":"none","readingSpeedWordsPerMinute":200,"locale":"und"})";

struct CallResult
{
    int32_t status = TS_INTERNAL_ERROR;
    std::string payload;
    bool hasBuffer = false;
};

CallResult Call(const std::string& text, const std::string& options)
{
    CallResult result;
    uint8_t* buffer = nullptr;
    uint64_t length = 0;

    const auto* input = reinterpret_cast<const uint8_t*>(text.data());
    const auto* optionsBytes = reinterpret_cast<const uint8_t*>(options.data());

    result.status = ts_analyze_utf8(input, text.size(), optionsBytes, options.size(), &buffer, &length);
    if (buffer != nullptr)
    {
        result.hasBuffer = true;
        result.payload.assign(reinterpret_cast<const char*>(buffer), static_cast<size_t>(length));
        ts_free_buffer(buffer);
    }
    return result;
}

CallResult CallText(const std::string& text)
{
    return Call(text, kDefaultOptions);
}

json AnalyzeJson(const std::string& text, const std::string& options = kDefaultOptions)
{
    const CallResult result = Call(text, options);
    if (result.status != TS_OK)
    {
        Fail("analysis failed with status " + std::to_string(result.status) + ": " + result.payload, __LINE__);
        return json::object();
    }
    return json::parse(result.payload);
}

uint64_t Statistic(const json& document, const char* name)
{
    return document.at("statistics").at(name).get<uint64_t>();
}

std::string OptionsWith(const std::string& extra)
{
    json options = json::parse(kDefaultOptions);
    const json patch = json::parse(extra);
    for (auto it = patch.begin(); it != patch.end(); ++it)
    {
        options[it.key()] = it.value();
    }
    return options.dump();
}

void TestUtf8Validation()
{
    Section("UTF-8 validation");
    const std::string ascii = "hello";
    TS_CHECK(textscope::UnicodeHelper::IsValidUtf8(
        reinterpret_cast<const uint8_t*>(ascii.data()), ascii.size()));

    const std::string cyrillic = "Привет";
    TS_CHECK(textscope::UnicodeHelper::IsValidUtf8(
        reinterpret_cast<const uint8_t*>(cyrillic.data()), cyrillic.size()));

    const std::string emoji = "\xF0\x9F\x98\x80"; /* U+1F600 */
    TS_CHECK(textscope::UnicodeHelper::IsValidUtf8(
        reinterpret_cast<const uint8_t*>(emoji.data()), emoji.size()));

    const std::string overlong = "\xC0\xAF";
    TS_CHECK(!textscope::UnicodeHelper::IsValidUtf8(
        reinterpret_cast<const uint8_t*>(overlong.data()), overlong.size()));

    const std::string surrogate = "\xED\xA0\x80"; /* U+D800 */
    TS_CHECK(!textscope::UnicodeHelper::IsValidUtf8(
        reinterpret_cast<const uint8_t*>(surrogate.data()), surrogate.size()));

    const std::string tooLarge = "\xF4\x90\x80\x80"; /* U+110000 */
    TS_CHECK(!textscope::UnicodeHelper::IsValidUtf8(
        reinterpret_cast<const uint8_t*>(tooLarge.data()), tooLarge.size()));

    const std::string truncated = "\xE2\x82";
    TS_CHECK(!textscope::UnicodeHelper::IsValidUtf8(
        reinterpret_cast<const uint8_t*>(truncated.data()), truncated.size()));

    const std::string loneContinuation = "\x80";
    TS_CHECK(!textscope::UnicodeHelper::IsValidUtf8(
        reinterpret_cast<const uint8_t*>(loneContinuation.data()), loneContinuation.size()));

    TS_CHECK(textscope::UnicodeHelper::IsValidUtf8(nullptr, 0));
}

void TestAbiContract()
{
    Section("C ABI contract");

    uint32_t version = 0;
    TS_EQ(TS_OK, ts_get_api_version(&version));
    TS_EQ(TS_API_VERSION, version);
    TS_EQ(TS_INVALID_ARGUMENT, ts_get_api_version(nullptr));

    /* Engine info */
    uint8_t* infoBuffer = nullptr;
    uint64_t infoLength = 0;
    TS_EQ(TS_OK, ts_get_engine_info(&infoBuffer, &infoLength));
    TS_CHECK(infoBuffer != nullptr);
    if (infoBuffer != nullptr)
    {
        const json info = json::parse(std::string(reinterpret_cast<char*>(infoBuffer), infoLength));
        TS_EQ(std::string("TextScope.Native"), info.at("name").get<std::string>());
        TS_EQ(std::string("1.0.0"), info.at("version").get<std::string>());
        TS_EQ(1u, info.at("apiVersion").get<uint32_t>());
        TS_EQ(std::string("ICU"), info.at("unicodeLibrary").get<std::string>());
        TS_CHECK(!info.at("unicodeVersion").get<std::string>().empty());
        ts_free_buffer(infoBuffer);
    }
    TS_EQ(TS_INVALID_ARGUMENT, ts_get_engine_info(nullptr, &infoLength));

    /* Null output pointers */
    uint8_t* buffer = nullptr;
    uint64_t length = 0;
    TS_EQ(TS_INVALID_ARGUMENT,
          ts_analyze_utf8(nullptr, 0, nullptr, 0, nullptr, &length));
    TS_EQ(TS_INVALID_ARGUMENT,
          ts_analyze_utf8(nullptr, 0, nullptr, 0, &buffer, nullptr));

    /* Null input with a length is an argument error; the error document is still released */
    buffer = nullptr;
    length = 0;
    TS_EQ(TS_INVALID_ARGUMENT, ts_analyze_utf8(nullptr, 5, nullptr, 0, &buffer, &length));
    TS_CHECK(buffer != nullptr);
    ts_free_buffer(buffer);

    buffer = nullptr;
    length = 0;
    TS_EQ(TS_INVALID_ARGUMENT,
          ts_analyze_utf8(reinterpret_cast<const uint8_t*>("abc"), 3, nullptr, 7, &buffer, &length));
    ts_free_buffer(buffer);

    /* Null input with length 0 is an empty document */
    CallResult empty = Call("", kDefaultOptions);
    TS_EQ(TS_OK, empty.status);
    TS_EQ(0, static_cast<int>(Statistic(json::parse(empty.payload), "characters")));

    /* Default options when the buffer is missing */
    buffer = nullptr;
    length = 0;
    TS_EQ(TS_OK, ts_analyze_utf8(reinterpret_cast<const uint8_t*>("one two"), 7, nullptr, 0, &buffer,
                                 &length));
    TS_CHECK(buffer != nullptr);
    ts_free_buffer(buffer);

    /* Double free and null free are no-ops */
    ts_free_buffer(nullptr);
    buffer = nullptr;
    length = 0;
    TS_EQ(TS_OK, ts_analyze_utf8(reinterpret_cast<const uint8_t*>("x"), 1, nullptr, 0, &buffer, &length));
    ts_free_buffer(buffer);
    ts_free_buffer(buffer);
    TS_EQ(0, static_cast<int>(ts_debug_outstanding_allocations()));

    /* Invalid UTF-8 reaches the caller as TS_INVALID_UTF8 plus an error document */
    const std::string invalid = "\xC3\x28";
    const CallResult invalidResult = Call(invalid, kDefaultOptions);
    TS_EQ(TS_INVALID_UTF8, invalidResult.status);
    TS_CHECK(invalidResult.hasBuffer);
    if (invalidResult.hasBuffer)
    {
        const json error = json::parse(invalidResult.payload);
        TS_CHECK(!error.at("success").get<bool>());
        TS_EQ(std::string("INVALID_UTF8"), error.at("error").at("code").get<std::string>());
    }

    /* Input over the 50 MiB limit is rejected before decoding */
    std::vector<uint8_t> huge(static_cast<size_t>(TS_MAX_INPUT_BYTES) + 1, 'a');
    uint8_t* hugeBuffer = nullptr;
    uint64_t hugeLength = 0;
    TS_EQ(TS_INPUT_TOO_LARGE,
          ts_analyze_utf8(huge.data(), huge.size(), nullptr, 0, &hugeBuffer, &hugeLength));
    if (hugeBuffer != nullptr)
    {
        ts_free_buffer(hugeBuffer);
    }

    /* UTF-8 BOM is skipped and never counted */
    const std::string withBom = "\xEF\xBB\xBF" "abc";
    TS_EQ(3, static_cast<int>(Statistic(AnalyzeJson(withBom), "characters")));
}

void TestOptionValidation()
{
    Section("Options JSON validation");

    struct Case
    {
        const char* options;
        const char* description;
    };

    const Case invalidCases[] = {
        { "not json", "malformed JSON" },
        { "[1,2,3]", "array instead of object" },
        { R"({"schemaVersion":2})", "unknown schema version" },
        { R"({"topCount":4})", "topCount below range" },
        { R"({"topCount":101})", "topCount above range" },
        { R"({"topCount":"twenty"})", "topCount wrong type" },
        { R"({"minimumFrequency":0})", "minimumFrequency below range" },
        { R"({"minimumFrequency":1000001})", "minimumFrequency above range" },
        { R"({"readingSpeedWordsPerMinute":49})", "reading speed below range" },
        { R"({"readingSpeedWordsPerMinute":1001})", "reading speed above range" },
        { R"({"excludeStopWords":"yes"})", "excludeStopWords wrong type" },
        { R"({"stopWordLanguage":"tlh"})", "unsupported stop word language" },
        { R"j({"locale":"(select)"})j", "locale with invalid characters" },
        { R"({"stopWords":{"a":1}})", "stopWords wrong type" },
        { R"({"stopWords":[1,2]})", "stopWords entries wrong type" },
    };

    for (const Case& testCase : invalidCases)
    {
        const CallResult result = Call("hello world", testCase.options);
        TS_EQ(TS_INVALID_OPTIONS, result.status);
        if (result.hasBuffer)
        {
            const json error = json::parse(result.payload);
            TS_EQ(std::string("INVALID_OPTIONS"), error.at("error").at("code").get<std::string>());
        }
    }

    /* Valid boundary values are accepted */
    TS_EQ(TS_OK, Call("a b c", OptionsWith(R"({"topCount":5})")).status);
    TS_EQ(TS_OK, Call("a b c", OptionsWith(R"({"topCount":100})")).status);
    TS_EQ(TS_OK, Call("a b c", OptionsWith(R"({"readingSpeedWordsPerMinute":50})")).status);
    TS_EQ(TS_OK, Call("a b c", OptionsWith(R"({"readingSpeedWordsPerMinute":1000})")).status);
    TS_EQ(TS_OK, Call("a b c", OptionsWith(R"({"locale":"en-US"})")).status);
    TS_EQ(TS_OK, Call("a b c", OptionsWith(R"({"stopWordLanguage":"uk"})")).status);

    /* Unknown keys are ignored for forward compatibility */
    TS_EQ(TS_OK, Call("a b c", OptionsWith(R"({"futureOption":true})")).status);

    /* Parsing rules directly */
    const textscope::AnalysisOptions defaults = textscope::JsonSerializer::ParseOptions(nullptr, 0);
    TS_EQ(20, defaults.topCount);
    TS_EQ(1u, defaults.minimumFrequency);
    TS_CHECK(!defaults.excludeStopWords);
    TS_EQ(200, defaults.readingSpeedWordsPerMinute);
    TS_EQ(std::string("und"), defaults.locale);
}

void TestCharacterStatistics()
{
    Section("Character statistics");

    json document = AnalyzeJson("");
    TS_EQ(0, static_cast<int>(Statistic(document, "characters")));
    TS_EQ(0, static_cast<int>(Statistic(document, "words")));
    TS_EQ(0, static_cast<int>(Statistic(document, "lines")));
    TS_EQ(0, static_cast<int>(Statistic(document, "paragraphs")));
    TS_EQ(0, static_cast<int>(Statistic(document, "sentencesEstimate")));
    TS_EQ(0, static_cast<int>(Statistic(document, "readingTimeMinutes")));
    TS_EQ_D(0.0, document.at("statistics").at("averageWordLength").get<double>(), 1e-9);

    /* Surrogate pair is one scalar value */
    document = AnalyzeJson("a\xF0\x9F\x98\x80" "b");
    TS_EQ(3, static_cast<int>(Statistic(document, "characters")));

    /* Combining marks are separate scalar values */
    document = AnalyzeJson("e\xCC\x81"); /* e + combining acute */
    TS_EQ(2, static_cast<int>(Statistic(document, "characters")));

    /* All Unicode whitespace is excluded, not only the ASCII space */
    document = AnalyzeJson("a b\tc\r\nd\xC2\xA0" "e"); /* NBSP */
    TS_EQ(10, static_cast<int>(Statistic(document, "characters")));
    TS_EQ(5, static_cast<int>(Statistic(document, "charactersWithoutWhitespace")));

    /* Punctuation only: characters without whitespace still counts it */
    document = AnalyzeJson("!!!");
    TS_EQ(3, static_cast<int>(Statistic(document, "characters")));
    TS_EQ(0, static_cast<int>(Statistic(document, "words")));

    /* Emoji are not words */
    document = AnalyzeJson("\xF0\x9F\x98\x80\xF0\x9F\x98\x80");
    TS_EQ(2, static_cast<int>(Statistic(document, "characters")));
    TS_EQ(0, static_cast<int>(Statistic(document, "words")));
}

void TestWordCounting()
{
    Section("Word counting");

    TS_EQ(1, static_cast<int>(Statistic(AnalyzeJson("hello"), "words")));
    TS_EQ(3, static_cast<int>(Statistic(AnalyzeJson("one two three"), "words")));
    TS_EQ(1, static_cast<int>(Statistic(AnalyzeJson("don't"), "words")));
    TS_EQ(2, static_cast<int>(Statistic(AnalyzeJson("well-known"), "words")));
    TS_EQ(4, static_cast<int>(Statistic(AnalyzeJson("cat, dog; bird: fish!"), "words")));
    TS_EQ(2, static_cast<int>(Statistic(AnalyzeJson("2026 year"), "words")));
    TS_EQ(1, static_cast<int>(Statistic(AnalyzeJson("3.14"), "words")));

    /* Average word length in scalar values */
    const json document = AnalyzeJson("ab cd");
    TS_EQ_D(2.0, document.at("statistics").at("averageWordLength").get<double>(), 1e-6);
}

void TestLineAndParagraphRules()
{
    Section("Lines and paragraphs");

    struct Case
    {
        const char* text;
        int lines;
        int paragraphs;
    };

    const Case cases[] = {
        { "", 0, 0 },
        { "abc", 1, 1 },
        { "abc\n", 2, 1 },
        { "abc\n\n", 3, 1 },
        { "a\nb", 2, 1 },
        { "a\r\nb", 2, 1 },
        { "a\rb", 2, 1 },
        { "a\n\nb", 3, 2 },
        { "a\n \n\t\nb", 4, 2 },
        { "\n\n", 3, 0 },
        { "   \n  ", 2, 0 },
        { "line1\nline2\nline3", 3, 1 },
    };

    for (const Case& testCase : cases)
    {
        const json document = AnalyzeJson(testCase.text);
        TS_EQ(testCase.lines, static_cast<int>(Statistic(document, "lines")));
        TS_EQ(testCase.paragraphs, static_cast<int>(Statistic(document, "paragraphs")));
    }

    /* Direct engine check of the same rules */
    const textscope::LineAndParagraphCount counted =
        textscope::ParagraphAnalyzer::Count(icu::UnicodeString::fromUTF8("a\n\nb"));
    TS_EQ(3, static_cast<int>(counted.lines));
    TS_EQ(2, static_cast<int>(counted.paragraphs));
}

void TestSentences()
{
    Section("Sentence estimation");

    TS_EQ(0, static_cast<int>(Statistic(AnalyzeJson(""), "sentencesEstimate")));
    TS_EQ(1, static_cast<int>(Statistic(AnalyzeJson("Hello"), "sentencesEstimate")));
    TS_EQ(2, static_cast<int>(Statistic(AnalyzeJson("Hello. World."), "sentencesEstimate")));
    TS_EQ(2, static_cast<int>(Statistic(AnalyzeJson("Привет. Как дела?"), "sentencesEstimate")));
    TS_EQ(0, static_cast<int>(Statistic(AnalyzeJson("!!! ???"), "sentencesEstimate")));
    TS_EQ(3, static_cast<int>(Statistic(AnalyzeJson("One. Two! Three?"), "sentencesEstimate")));
}

void TestReadingTime()
{
    Section("Reading time");

    std::string text;
    for (int i = 0; i < 200; ++i)
    {
        text += "word ";
    }
    json document = AnalyzeJson(text);
    TS_EQ(1, static_cast<int>(Statistic(document, "readingTimeMinutes")));

    text += "extra";
    document = AnalyzeJson(text);
    TS_EQ(2, static_cast<int>(Statistic(document, "readingTimeMinutes")));

    /* Only one word already costs one minute */
    TS_EQ(1, static_cast<int>(Statistic(AnalyzeJson("one"), "readingTimeMinutes")));
    TS_EQ(0, static_cast<int>(Statistic(AnalyzeJson("  \t\n "), "readingTimeMinutes")));
}

void TestFrequency()
{
    Section("Word frequency");

    /* Empty text -> empty table */
    json document = AnalyzeJson("");
    TS_CHECK(document.at("topWords").empty());
    TS_EQ(0, static_cast<int>(document.at("frequencyDenominator").get<uint64_t>()));

    document = AnalyzeJson("a b a");
    const json& words = document.at("topWords");
    TS_EQ(2u, static_cast<unsigned>(words.size()));
    TS_EQ(std::string("a"), words[0].at("word").get<std::string>());
    TS_EQ(2u, static_cast<unsigned>(words[0].at("count").get<uint64_t>()));
    TS_EQ(1, words[0].at("rank").get<int>());
    TS_EQ_D(66.6667, words[0].at("percentage").get<double>(), 1e-3);
    TS_EQ(std::string("b"), words[1].at("word").get<std::string>());
    TS_EQ_D(33.3333, words[1].at("percentage").get<double>(), 1e-3);
    TS_EQ(3u, static_cast<unsigned>(document.at("frequencyDenominator").get<uint64_t>()));

    /* Ties are ordered by the normalised key */
    document = AnalyzeJson("zebra apple mango");
    const json& tied = document.at("topWords");
    TS_EQ(std::string("apple"), tied[0].at("word").get<std::string>());
    TS_EQ(std::string("mango"), tied[1].at("word").get<std::string>());
    TS_EQ(std::string("zebra"), tied[2].at("word").get<std::string>());
    TS_EQ(3, tied[2].at("rank").get<int>());

    /* Case folding merges duplicates, display form is the first spelling */
    document = AnalyzeJson("The the THE");
    TS_EQ(1u, static_cast<unsigned>(document.at("topWords").size()));
    TS_EQ(std::string("The"), document.at("topWords")[0].at("word").get<std::string>());
    TS_EQ(std::string("the"), document.at("topWords")[0].at("normalizedWord").get<std::string>());
    TS_EQ(3u, static_cast<unsigned>(document.at("topWords")[0].at("count").get<uint64_t>()));

    /* NFC and NFD of the same word are merged, diacritics are preserved */
    document = AnalyzeJson("caf\xC3\xA9 cafe\xCC\x81 cafe"); /* café (NFC), café (NFD), cafe */
    TS_EQ(2u, static_cast<unsigned>(document.at("topWords").size()));
    TS_EQ(2u, static_cast<unsigned>(document.at("topWords")[0].at("count").get<uint64_t>()));
    TS_EQ(std::string("cafe"), document.at("topWords")[1].at("word").get<std::string>());

    /* topCount limits the table but not the denominator */
    std::string many;
    for (int i = 0; i < 30; ++i)
    {
        many += "word" + std::to_string(i) + " ";
    }
    document = AnalyzeJson(many, OptionsWith(R"({"topCount":5})"));
    TS_EQ(5u, static_cast<unsigned>(document.at("topWords").size()));
    TS_EQ(30u, static_cast<unsigned>(document.at("frequencyDenominator").get<uint64_t>()));

    /* minimumFrequency filters the table, the denominator stays the full token count */
    document = AnalyzeJson("a a b", OptionsWith(R"({"minimumFrequency":2})"));
    TS_EQ(1u, static_cast<unsigned>(document.at("topWords").size()));
    TS_EQ(3u, static_cast<unsigned>(document.at("frequencyDenominator").get<uint64_t>()));

    /* Stop words change the denominator and the table only */
    const json withStopWords =
        AnalyzeJson("the cat and the dog",
                    OptionsWith(R"({"excludeStopWords":true,"stopWords":["the","and"]})"));
    TS_EQ(5u, static_cast<unsigned>(Statistic(withStopWords, "words")));
    TS_EQ(2u, static_cast<unsigned>(withStopWords.at("frequencyDenominator").get<uint64_t>()));
    TS_EQ(2u, static_cast<unsigned>(withStopWords.at("topWords").size()));

    /* Stop word matching uses the same normalisation pipeline */
    const json caseStopWords =
        AnalyzeJson("THE cat", OptionsWith(R"({"excludeStopWords":true,"stopWords":["the"]})"));
    TS_EQ(1u, static_cast<unsigned>(caseStopWords.at("frequencyDenominator").get<uint64_t>()));
}

void TestScripts()
{
    Section("Unicode scripts");

    struct Case
    {
        const char* text;
        int words;
        const char* name;
    };

    const Case cases[] = {
        { "Hello world", 2, "latin" },
        { "Привет мир", 2, "cyrillic" },
        { "Γειά σου κόσμε", 3, "greek" },
        { "مرحبا بالعالم", 2, "arabic" },
        { "שלום עולם", 2, "hebrew" },
        { "Բարեւ աշխարհ", 2, "armenian" },
        { "გამარჯობა მსოფლიო", 2, "georgian" },
        { "नमस्ते दुनिया", 2, "devanagari" },
        { "হ্যালো বিশ্ব", 2, "bengali" },
    };

    for (const Case& testCase : cases)
    {
        const json document = AnalyzeJson(testCase.text);
        const uint64_t characters = Statistic(document, "characters");
        TS_CHECK(characters > 0);
        TS_EQ(testCase.words, static_cast<int>(Statistic(document, "words")));
        TS_CHECK(Statistic(document, "sentencesEstimate") >= 1);
        std::cout << "  " << testCase.name << ": words=" << Statistic(document, "words")
                  << " chars=" << characters << "\n";
    }

    /* CJK: ICU dictionary based segmentation, every scalar value counts exactly once */
    json document = AnalyzeJson("中文测试");
    TS_EQ(4, static_cast<int>(Statistic(document, "characters")));
    TS_CHECK(Statistic(document, "words") >= 1);

    /* Thai has no spaces: segmentation comes from the ICU dictionary. */
    document = AnalyzeJson("สวัสดีชาวโลก");
    TS_EQ(12, static_cast<int>(Statistic(document, "characters")));
    TS_CHECK(Statistic(document, "words") >= 1);
    std::cout << "  thai: words=" << Statistic(document, "words") << "\n";

    document = AnalyzeJson("日本語のテキストです");
    TS_EQ(10, static_cast<int>(Statistic(document, "characters")));
    TS_CHECK(Statistic(document, "words") >= 1);

    document = AnalyzeJson("한국어 텍스트");
    TS_EQ(2, static_cast<int>(Statistic(document, "words")));

    /* Mixed scripts, digits and emoji in one document */
    document = AnalyzeJson("Hello Привет 中文 123 \xF0\x9F\x98\x80 مرحبا");
    TS_CHECK(Statistic(document, "words") >= 5);
    TS_CHECK(Statistic(document, "characters") > 20);

    /* Arabizi / Hebrew numbers */
    document = AnalyzeJson("\xD7\xA9\xD7\x9C\xD7\x95\xD7\x9D 2026");
    TS_EQ(2, static_cast<int>(Statistic(document, "words")));
}

void TestConcurrency()
{
    Section("Concurrency");

    const std::string text = "alpha beta gamma alpha beta alpha Привет мир 日本語";
    const json reference = AnalyzeJson(text);

    std::atomic<int> mismatches{ 0 };
    std::vector<std::thread> threads;
    for (int threadIndex = 0; threadIndex < 8; ++threadIndex)
    {
        threads.emplace_back([&]() {
            for (int iteration = 0; iteration < 40; ++iteration)
            {
                uint8_t* buffer = nullptr;
                uint64_t length = 0;
                const int32_t status = ts_analyze_utf8(
                    reinterpret_cast<const uint8_t*>(text.data()), text.size(), nullptr, 0, &buffer,
                    &length);
                if (status != TS_OK || buffer == nullptr)
                {
                    ++mismatches;
                    continue;
                }
                const json document =
                    json::parse(std::string(reinterpret_cast<char*>(buffer), static_cast<size_t>(length)));
                ts_free_buffer(buffer);
                if (document.at("statistics") != reference.at("statistics") ||
                    document.at("topWords") != reference.at("topWords"))
                {
                    ++mismatches;
                }
            }
        });
    }
    for (std::thread& thread : threads)
    {
        thread.join();
    }

    TS_EQ(0, mismatches.load());
    TS_EQ(0, static_cast<int>(ts_debug_outstanding_allocations()));
}

void TestNormalisationHelpers()
{
    Section("Normalisation helpers");

    icu::UnicodeString composed = icu::UnicodeString::fromUTF8("caf\xC3\xA9");
    icu::UnicodeString decomposed = icu::UnicodeString::fromUTF8("cafe\xCC\x81");
    icu::UnicodeString key1;
    icu::UnicodeString key2;
    TS_CHECK(textscope::UnicodeHelper::NormalizeWordKey(composed, key1));
    TS_CHECK(textscope::UnicodeHelper::NormalizeWordKey(decomposed, key2));
    TS_CHECK(key1 == key2);

    icu::UnicodeString upper = icu::UnicodeString::fromUTF8("\xD0\x9F\xD0\xA0\xD0\x98\xD0\x92\xD0\x95\xD0\xA2");
    icu::UnicodeString lower = icu::UnicodeString::fromUTF8("\xD0\xBF\xD1\x80\xD0\xB8\xD0\xB2\xD0\xB5\xD1\x82");
    icu::UnicodeString folded;
    TS_CHECK(textscope::UnicodeHelper::FoldCase(upper, folded));
    TS_CHECK(folded == lower);

    /* Full case folding of the German sharp s and the Turkish dotted I */
    icu::UnicodeString sharpS = icu::UnicodeString::fromUTF8("Stra\xC3\x9F" "e");
    icu::UnicodeString sharpSFolded;
    TS_CHECK(textscope::UnicodeHelper::FoldCase(sharpS, sharpSFolded));
    TS_EQ(7, sharpSFolded.length());

    TS_EQ(std::string("don't"), textscope::UnicodeHelper::ToUtf8(
                                    icu::UnicodeString::fromUTF8("don't")));

    /* Locale resolution */
    TS_EQ(std::string("uk"), std::string(textscope::TextTokenizer::ResolveLocale("uk").getLanguage()));
    /* "und" resolves to the ICU root locale, which has an empty language tag. */
    TS_EQ(std::string(""), std::string(textscope::TextTokenizer::ResolveLocale("und").getLanguage()));
}

void TestTiming()
{
    Section("Timing (informational)");

    std::string text;
    text.reserve(4000000);
    const char* fragment = "the quick brown fox jumps over the lazy dog. ";
    while (text.size() < 2000000)
    {
        text += fragment;
    }

    const auto start = std::chrono::steady_clock::now();
    const json document = AnalyzeJson(text);
    const auto elapsed = std::chrono::duration_cast<std::chrono::milliseconds>(
                             std::chrono::steady_clock::now() - start)
                             .count();

    std::cout << "  analysed " << text.size() << " bytes in " << elapsed << " ms, words="
              << Statistic(document, "words") << "\n";
    TS_CHECK(Statistic(document, "words") > 0);
}

} // namespace

int main()
{
    std::cout << "TextScope native tests\n";

    TestUtf8Validation();
    TestAbiContract();
    TestOptionValidation();
    TestCharacterStatistics();
    TestWordCounting();
    TestLineAndParagraphRules();
    TestSentences();
    TestReadingTime();
    TestFrequency();
    TestScripts();
    TestConcurrency();
    TestNormalisationHelpers();
    TestTiming();

    std::cout << "\nchecks: " << g_checks << ", failures: " << g_failures << "\n";
    if (g_failures == 0)
    {
        std::cout << "NATIVE TESTS PASSED\n";
        return 0;
    }
    std::cout << "NATIVE TESTS FAILED\n";
    return 1;
}
