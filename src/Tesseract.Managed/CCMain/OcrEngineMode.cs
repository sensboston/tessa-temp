// Port of the OcrEngineMode enum of Tesseract 5.5.5 include/tesseract/publictypes.h.

namespace Tesseract.CCMain;

/// <summary>When Tesseract/Cube is run, which engine is used (publictypes.h: OcrEngineMode).</summary>
internal enum OcrEngineMode
{
    OEM_TESSERACT_ONLY = 0,          // Run Tesseract only - fastest; legacy engine, not in this build.
    OEM_LSTM_ONLY = 1,               // Run just the LSTM line recognizer.
    OEM_TESSERACT_LSTM_COMBINED = 2, // Run the LSTM recognizer, but allow fallback to Tesseract.
    OEM_DEFAULT = 3,                 // Specify this mode when calling init_tesseract.
    OEM_COUNT,                       // Number of OEMs
}
