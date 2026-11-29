#pragma once

#include "AnalysisTypes.h"

#include <cstdint>

namespace textscope {

/*
 * Orchestrates a single analysis. Stateless and safe to call from many threads at once:
 * every call owns all of its data.
 */
class AnalysisEngine
{
public:
    static AnalysisResult Analyze(const uint8_t* inputUtf8, uint64_t inputLength,
                                  const AnalysisOptions& options);
};

} // namespace textscope
