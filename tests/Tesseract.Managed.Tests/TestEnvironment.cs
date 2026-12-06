// Test process setup. The parameter dotproduct has the default "auto", which selects the SIMD
// float kernels of the machine. They are not bit-equal to the generic sum that the native
// reference uses, so the tests that do not name a kernel run with the generic sum: the
// environment variable is what "auto" reads. The SIMD tests name their kernels.
using System;
using System.Runtime.CompilerServices;
using Tesseract.Arch;

namespace Tesseract.Tests;

internal static class TestEnvironment
{
    [ModuleInitializer]
    internal static void Initialize()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable(FloatSimdKernels.OverrideVariable)))
        {
            Environment.SetEnvironmentVariable(FloatSimdKernels.OverrideVariable, "generic");
        }
    }
}
