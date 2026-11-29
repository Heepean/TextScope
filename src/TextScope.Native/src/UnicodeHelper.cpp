#include "UnicodeHelper.h"

#include <unicode/normalizer2.h>
#include <unicode/uchar.h>
#include <unicode/ustring.h>
#include <unicode/utf8.h>

#include <limits>
#include <memory>

namespace textscope {

namespace {

bool DecodeUtf8CodePoint(const uint8_t* data, uint64_t length, uint64_t& index, UChar32& outCodePoint)
{
    const uint8_t first = data[index];
    if (first < 0x80)
    {
        outCodePoint = first;
        ++index;
        return true;
    }

    uint32_t codePoint = 0;
    uint32_t extraBytes = 0;
    uint32_t minimum = 0;

    if ((first & 0xE0) == 0xC0)
    {
        codePoint = first & 0x1Fu;
        extraBytes = 1;
        minimum = 0x80u;
    }
    else if ((first & 0xF0) == 0xE0)
    {
        codePoint = first & 0x0Fu;
        extraBytes = 2;
        minimum = 0x800u;
    }
    else if ((first & 0xF8) == 0xF0)
    {
        codePoint = first & 0x07u;
        extraBytes = 3;
        minimum = 0x10000u;
    }
    else
    {
        return false;
    }

    if (index + extraBytes >= length)
    {
        return false;
    }

    for (uint32_t i = 1; i <= extraBytes; ++i)
    {
        const uint8_t next = data[index + i];
        if ((next & 0xC0) != 0x80)
        {
            return false;
        }
        codePoint = (codePoint << 6) | (next & 0x3Fu);
    }

    if (codePoint < minimum || codePoint > 0x10FFFFu)
    {
        return false;
    }
    if (codePoint >= 0xD800u && codePoint <= 0xDFFFu)
    {
        return false;
    }

    outCodePoint = static_cast<UChar32>(codePoint);
    index += extraBytes + 1;
    return true;
}

} // namespace

bool UnicodeHelper::IsContinuationByte(uint8_t value)
{
    return (value & 0xC0) == 0x80;
}

bool UnicodeHelper::IsValidUtf8(const uint8_t* data, uint64_t length)
{
    uint64_t index = 0;
    while (index < length)
    {
        UChar32 codePoint = 0;
        if (!DecodeUtf8CodePoint(data, length, index, codePoint))
        {
            return false;
        }
    }
    return true;
}

bool UnicodeHelper::FromUtf8(const uint8_t* data, uint64_t length, icu::UnicodeString& out)
{
    if (length > static_cast<uint64_t>(std::numeric_limits<int32_t>::max()))
    {
        return false;
    }

    if (length == 0 || data == nullptr)
    {
        out.remove();
        return true;
    }

    /*
     * The input has already been validated by IsValidUtf8(), so one conversion pass is
     * enough. fromUTF8() is the documented entry point and never aliases caller memory.
     */
    out = icu::UnicodeString::fromUTF8(
        icu::StringPiece(reinterpret_cast<const char*>(data), static_cast<int32_t>(length)));
    return true;
}

std::string UnicodeHelper::ToUtf8(const icu::UnicodeString& value)
{
    std::string result;
    value.toUTF8String(result);
    return result;
}

uint64_t UnicodeHelper::CountScalarValues(const icu::UnicodeString& value)
{
    uint64_t count = 0;
    const int32_t length = value.length();
    for (int32_t i = 0; i < length;)
    {
        UChar32 codePoint = 0;
        U16_NEXT(value.getBuffer(), i, length, codePoint);
        ++count;
    }
    return count;
}

bool UnicodeHelper::IsWhitespace(UChar32 codePoint)
{
    return u_isUWhiteSpace(codePoint) != 0;
}

bool UnicodeHelper::IsLetterOrDigit(UChar32 codePoint)
{
    return u_isalnum(codePoint) != 0;
}

bool UnicodeHelper::NormalizeNfc(const icu::UnicodeString& input, icu::UnicodeString& output)
{
    UErrorCode status = U_ZERO_ERROR;
    const icu::Normalizer2* nfc = icu::Normalizer2::getNFCInstance(status);
    if (U_FAILURE(status) || nfc == nullptr)
    {
        return false;
    }
    status = U_ZERO_ERROR;
    nfc->normalize(input, output, status);
    return U_SUCCESS(status);
}

bool UnicodeHelper::FoldCase(const icu::UnicodeString& input, icu::UnicodeString& output)
{
    output = input;
    output.foldCase(U_FOLD_CASE_DEFAULT);
    return true;
}

bool UnicodeHelper::NormalizeWordKey(const icu::UnicodeString& input, icu::UnicodeString& output)
{
    icu::UnicodeString composed;
    if (!NormalizeNfc(input, composed))
    {
        return false;
    }
    icu::UnicodeString folded;
    if (!FoldCase(composed, folded))
    {
        return false;
    }
    return NormalizeNfc(folded, output);
}

bool UnicodeHelper::IsAscii(const icu::UnicodeString& value)
{
    const int32_t length = value.length();
    for (int32_t i = 0; i < length; ++i)
    {
        if (value[i] > 0x7F)
        {
            return false;
        }
    }
    return true;
}

void UnicodeHelper::AsciiToLower(const icu::UnicodeString& input, icu::UnicodeString& output)
{
    output = input;
    const int32_t length = output.length();
    for (int32_t i = 0; i < length; ++i)
    {
        UChar unit = output[i];
        if (unit >= u'A' && unit <= u'Z')
        {
            output.setCharAt(i, static_cast<UChar>(unit + 32));
        }
    }
}

} // namespace textscope
