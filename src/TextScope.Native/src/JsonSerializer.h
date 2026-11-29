#pragma once

#include "AnalysisTypes.h"

#include <cstdint>
#include <string>

namespace textscope {

/* JSON contract helpers. Every parse failure is reported as TS_INVALID_OPTIONS. */
class JsonSerializer
{
public:
    static AnalysisOptions ParseOptions(const uint8_t* data, uint64_t length);

    static std::string SerializeResult(const AnalysisResult& result);

    static std::string SerializeError(StatusCode code, const std::string& message);

    static std::string SerializeEngineInfo();

    static const char* StatusCodeName(StatusCode code);
};

} // namespace textscope
