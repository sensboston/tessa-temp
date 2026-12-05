// Double-precision math entry points used by ports whose upstream source calls glibc/libm.
//
// Sqrt/Sqrtf use the hardware IEEE square-root operations exposed by the runtime. Atan2, Sin,
// and Cos currently delegate to the host runtime; their cross-platform last-bit agreement with
// glibc is not established. LLSQ vector-fit tests therefore use the upstream test's tolerance,
// and the arithmetic-only fitting oracle deliberately does not serialize those results.
using System;

namespace Tesseract.CCUtil;

internal static partial class GlibcMath
{
    // glibc 2.39 e_atan2.c: __ieee754_atan2.
    internal static double Atan2(double y, double x) => Math.Atan2(y, x);

    // glibc 2.39 dbl-64/s_sin.c: __sin.
    internal static double Sin(double value) => Math.Sin(value);

    // glibc 2.39 dbl-64/s_sin.c: __cos.
    internal static double Cos(double value) => Math.Cos(value);

    // glibc 2.39 sysdeps/ieee754/dbl-64/e_sqrt.c: sqrt. On negative inputs, glibc's x87
    // invalid-operation result is a negative quiet NaN; Math.Sqrt canonicalizes it to positive.
    internal static double Sqrt(double value)
    {
        if (value < 0.0)
        {
            return BitConverter.Int64BitsToDouble(unchecked((long)0xfff8000000000000UL));
        }
        return Math.Sqrt(value);
    }

    // glibc 2.39 sysdeps/ieee754/flt-32/e_sqrtf.c: sqrtf.
    internal static float Sqrtf(float value) => MathF.Sqrt(value);
}
