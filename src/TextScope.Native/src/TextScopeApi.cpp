#include "TextScopeApi.h"

#include "AnalysisEngine.h"
#include "AnalysisTypes.h"
#include "JsonSerializer.h"
#include "UnicodeHelper.h"

#include <atomic>
#include <cstdlib>
#include <cstring>
#include <mutex>
#include <new>
#include <string>
#include <unordered_map>

/*
 * ABI implementation notes
 * ------------------------
 * - Every exported entry point is noexcept and catches everything.
 * - Output buffers carry an 8-byte aligned header that records a magic value and the
 *   payload length. ts_free_buffer() only releases pointers that this DLL allocated and
 *   still tracks, so a double free or a foreign pointer is a harmless no-op.
 * - No global mutable state is used for the analysis itself; only the allocation
 *   registry is shared, and it is guarded by a mutex.
 */

namespace {

constexpr uint64_t kBufferMagic = 0x5453425546460001ull;
constexpr uint64_t kMaxResponseBytes = 64ull * 1024ull * 1024ull;

struct AllocationHeader
{
    uint64_t magic;
    uint64_t length;
};

std::mutex g_allocationMutex;
std::unordered_map<void*, uint64_t> g_liveBuffers;
std::atomic<uint64_t> g_liveCount{ 0 };

/*
 * Copies payload into a freshly allocated buffer and hands ownership to the caller.
 * Returns false when the payload is too large or the allocation failed.
 */
bool WriteOutputBuffer(const std::string& payload, uint8_t** outPointer, uint64_t* outLength) noexcept
{
    if (outPointer == nullptr || outLength == nullptr)
    {
        return false;
    }
    if (payload.size() > kMaxResponseBytes)
    {
        return false;
    }

    const uint64_t totalSize = sizeof(AllocationHeader) + payload.size() + 1;
    void* raw = std::malloc(static_cast<size_t>(totalSize));
    if (raw == nullptr)
    {
        return false;
    }

    auto* header = static_cast<AllocationHeader*>(raw);
    header->magic = kBufferMagic;
    header->length = payload.size();

    auto* payloadBytes = reinterpret_cast<uint8_t*>(header + 1);
    if (!payload.empty())
    {
        std::memcpy(payloadBytes, payload.data(), payload.size());
    }
    payloadBytes[payload.size()] = 0;

    {
        std::lock_guard<std::mutex> guard(g_allocationMutex);
        g_liveBuffers.emplace(payloadBytes, totalSize);
    }
    g_liveCount.fetch_add(1, std::memory_order_relaxed);

    *outPointer = payloadBytes;
    *outLength = payload.size();
    return true;
}

int32_t EmitError(textscope::StatusCode code, const std::string& message, uint8_t** outPointer,
                  uint64_t* outLength) noexcept
{
    const int32_t status = static_cast<int32_t>(code);
    try
    {
        const std::string payload = textscope::JsonSerializer::SerializeError(code, message);
        if (!WriteOutputBuffer(payload, outPointer, outLength))
        {
            return status == TS_OK ? TS_INTERNAL_ERROR : status;
        }
    }
    catch (...)
    {
        /* The status code is still a valid answer; the caller must handle a null buffer. */
    }
    return status;
}

} // namespace

extern "C" {

int32_t __cdecl ts_get_api_version(uint32_t* out_version) noexcept
{
    try
    {
        if (out_version == nullptr)
        {
            return TS_INVALID_ARGUMENT;
        }
        *out_version = TS_API_VERSION;
        return TS_OK;
    }
    catch (...)
    {
        return TS_INTERNAL_ERROR;
    }
}

int32_t __cdecl ts_get_engine_info(uint8_t** out_json_utf8, uint64_t* out_length) noexcept
{
    try
    {
        if (out_json_utf8 == nullptr || out_length == nullptr)
        {
            return TS_INVALID_ARGUMENT;
        }
        *out_json_utf8 = nullptr;
        *out_length = 0;

        const std::string payload = textscope::JsonSerializer::SerializeEngineInfo();
        if (!WriteOutputBuffer(payload, out_json_utf8, out_length))
        {
            return TS_OUT_OF_MEMORY;
        }
        return TS_OK;
    }
    catch (const std::bad_alloc&)
    {
        return TS_OUT_OF_MEMORY;
    }
    catch (...)
    {
        return TS_INTERNAL_ERROR;
    }
}

int32_t __cdecl ts_analyze_utf8(const uint8_t* input_utf8, uint64_t input_length,
                                const uint8_t* options_json_utf8, uint64_t options_length,
                                uint8_t** out_json_utf8, uint64_t* out_length) noexcept
{
    try
    {
        if (out_json_utf8 == nullptr || out_length == nullptr)
        {
            return TS_INVALID_ARGUMENT;
        }
        *out_json_utf8 = nullptr;
        *out_length = 0;

        if (input_utf8 == nullptr && input_length > 0)
        {
            return EmitError(textscope::StatusCode::InvalidArgument, "Input buffer is null.",
                             out_json_utf8, out_length);
        }
        if (options_json_utf8 == nullptr && options_length > 0)
        {
            return EmitError(textscope::StatusCode::InvalidArgument, "Options buffer is null.",
                             out_json_utf8, out_length);
        }

        const textscope::AnalysisOptions options =
            textscope::JsonSerializer::ParseOptions(options_json_utf8, options_length);

        const textscope::AnalysisResult result =
            textscope::AnalysisEngine::Analyze(input_utf8, input_length, options);

        const std::string payload = textscope::JsonSerializer::SerializeResult(result);
        if (!WriteOutputBuffer(payload, out_json_utf8, out_length))
        {
            return EmitError(textscope::StatusCode::OutOfMemory,
                             "The result document could not be allocated.", out_json_utf8, out_length);
        }
        return TS_OK;
    }
    catch (const textscope::AnalysisException& error)
    {
        std::string message;
        try
        {
            message = error.message();
        }
        catch (...)
        {
            message = "Analysis failed.";
        }
        return EmitError(error.code(), message, out_json_utf8, out_length);
    }
    catch (const std::bad_alloc&)
    {
        return EmitError(textscope::StatusCode::OutOfMemory, "Native memory allocation failed.",
                         out_json_utf8, out_length);
    }
    catch (...)
    {
        return EmitError(textscope::StatusCode::InternalError, "Unexpected native failure.",
                         out_json_utf8, out_length);
    }
}

void __cdecl ts_free_buffer(void* buffer) noexcept
{
    try
    {
        if (buffer == nullptr)
        {
            return;
        }

        void* raw = nullptr;
        {
            std::lock_guard<std::mutex> guard(g_allocationMutex);
            const auto found = g_liveBuffers.find(buffer);
            if (found == g_liveBuffers.end())
            {
                /* Not ours, or already released: never free a pointer we do not own. */
                return;
            }
            g_liveBuffers.erase(found);
            raw = reinterpret_cast<void*>(static_cast<AllocationHeader*>(buffer) - 1);
        }

        auto* header = static_cast<AllocationHeader*>(raw);
        header->magic = 0; /* makes a double free detectable if the pointer is reused */
        header->length = 0;
        std::free(raw);
        g_liveCount.fetch_sub(1, std::memory_order_relaxed);
    }
    catch (...)
    {
        /* Never throw across the ABI. */
    }
}

uint64_t __cdecl ts_debug_outstanding_allocations(void) noexcept
{
    try
    {
        return g_liveCount.load(std::memory_order_relaxed);
    }
    catch (...)
    {
        return 0;
    }
}

} // extern "C"
