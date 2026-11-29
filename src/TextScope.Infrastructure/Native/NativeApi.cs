using System.Runtime.InteropServices;

namespace TextScope.Infrastructure.Native;

/// <summary>
/// Declarations of the TextScope.Native C ABI (see include/TextScopeApi.h). Signatures must
/// match the header exactly: cdecl, explicit lengths and UTF-8 byte buffers.
/// </summary>
internal static unsafe class NativeApi
{
    private const string DllName = "TextScope.Native.dll";

    internal const int Ok = 0;
    internal const int InvalidArgument = 1;
    internal const int InvalidUtf8 = 2;
    internal const int InputTooLarge = 3;
    internal const int InvalidOptions = 4;
    internal const int InternalError = 5;
    internal const int OutOfMemory = 6;

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern int ts_get_api_version(out uint version);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern int ts_get_engine_info(out IntPtr output, out ulong outputLength);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern int ts_analyze_utf8(byte* input, ulong inputLength, byte* options,
        ulong optionsLength, out IntPtr output, out ulong outputLength);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern void ts_free_buffer(IntPtr buffer);

    [DllImport(DllName, CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    internal static extern ulong ts_debug_outstanding_allocations();
}
