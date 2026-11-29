/*
 * TextScope.Native — stable C ABI (version 1).
 *
 * Rules enforced by this header:
 *   - calling convention: __cdecl on x86/x64;
 *   - all strings cross the boundary as UTF-8 byte buffers with an explicit length;
 *   - no C++ types (std::string, std::wstring, bool, STL containers, classes) are
 *     part of the ABI surface;
 *   - every exported function is noexcept and never lets an exception escape;
 *   - output buffers are allocated by this DLL and must be released with
 *     ts_free_buffer() from this same DLL;
 *   - input buffers are owned by the caller and are only read during the call.
 */
#ifndef TEXTSCOPE_NATIVE_API_H
#define TEXTSCOPE_NATIVE_API_H

#include <stdint.h>

#if defined(_WIN32)
#define TS_CALLING_CONVENTION __cdecl
#if defined(TEXTSCOPE_NATIVE_BUILD)
#define TS_API __declspec(dllexport)
#else
#define TS_API __declspec(dllimport)
#endif
#else
#define TS_CALLING_CONVENTION
#define TS_API __attribute__((visibility("default")))
#endif

#ifdef __cplusplus
#define TS_NOEXCEPT noexcept
extern "C" {
#else
#define TS_NOEXCEPT
#endif

/* Current API version returned by ts_get_api_version(). */
#define TS_API_VERSION 1u

/* Status codes. No other numbers are ever returned. */
enum TsStatusCode
{
    TS_OK = 0,
    TS_INVALID_ARGUMENT = 1,
    TS_INVALID_UTF8 = 2,
    TS_INPUT_TOO_LARGE = 3,
    TS_INVALID_OPTIONS = 4,
    TS_INTERNAL_ERROR = 5,
    TS_OUT_OF_MEMORY = 6
};

/* Largest accepted UTF-8 input, in bytes (50 MiB). */
#define TS_MAX_INPUT_BYTES 52428800ull

/*
 * Writes the supported API version into out_version.
 * Returns TS_OK or TS_INVALID_ARGUMENT (null out_version).
 */
TS_API int32_t TS_CALLING_CONVENTION ts_get_api_version(uint32_t* out_version) TS_NOEXCEPT;

/*
 * Returns a UTF-8 JSON object describing the engine:
 * {"name":..,"version":..,"apiVersion":..,"unicodeLibrary":..,"unicodeVersion":..}
 * The buffer must be released with ts_free_buffer().
 */
TS_API int32_t TS_CALLING_CONVENTION ts_get_engine_info(uint8_t** out_json_utf8,
                                                       uint64_t* out_length) TS_NOEXCEPT;

/*
 * Analyses input_utf8[0..input_length) using options_json_utf8[0..options_length).
 *
 *   - input_utf8 == NULL with input_length == 0 is accepted and means "empty document";
 *   - input_utf8 == NULL with input_length > 0 is TS_INVALID_ARGUMENT;
 *   - options_json_utf8 == NULL with options_length == 0 means "default options";
 *   - options_json_utf8 == NULL with options_length > 0 is TS_INVALID_ARGUMENT;
 *   - input larger than TS_MAX_INPUT_BYTES is TS_INPUT_TOO_LARGE;
 *   - a UTF-8 BOM at the very beginning of the input is skipped.
 *
 * On TS_OK the output is the analysis JSON document (schemaVersion 1).
 * On a recoverable error the output is the error JSON document and the status is
 * the matching code. When no buffer could be produced, the outputs stay NULL/0.
 */
TS_API int32_t TS_CALLING_CONVENTION ts_analyze_utf8(const uint8_t* input_utf8,
                                                    uint64_t input_length,
                                                    const uint8_t* options_json_utf8,
                                                    uint64_t options_length,
                                                    uint8_t** out_json_utf8,
                                                    uint64_t* out_length) TS_NOEXCEPT;

/* Releases a buffer produced by this DLL. NULL is a safe no-op. */
TS_API void TS_CALLING_CONVENTION ts_free_buffer(void* buffer) TS_NOEXCEPT;

/* Diagnostic helper used by the automated tests: number of live allocations. */
TS_API uint64_t TS_CALLING_CONVENTION ts_debug_outstanding_allocations(void) TS_NOEXCEPT;

#ifdef __cplusplus
} /* extern "C" */
#endif

#endif /* TEXTSCOPE_NATIVE_API_H */
