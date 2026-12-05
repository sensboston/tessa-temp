// Minimal port surface for tprintf from ccutil/tprintf.h and ccutil/tprintf.cpp,
// Tesseract 5.5.5. Diagnostic output is silent unless a consumer installs a sink.

using System;

namespace Tesseract.CCUtil;

/// <summary>Internal diagnostics used in place of upstream tprintf.</summary>
internal static class TessLog
{
    internal static Action<string>? Sink { get; set; }

    /// <summary>tprintf from ccutil/tprintf.cpp.</summary>
    internal static void TPrintf(string message)
    {
        Sink?.Invoke(message);
    }
}
