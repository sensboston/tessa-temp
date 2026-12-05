// Port of Tesseract 5.5.5 include/tesseract/ocrclass.h: ETEXT_DESC, the progress monitor that
// TessBaseAPI::Recognize passes to Tesseract::recog_all_words.
//
// Not ported: EANYCODE_CHAR and the text[] buffer (the old HP/Tesseract text output interface;
// nothing in the LSTM path writes to it), and the plain C function pointer PROGRESS_FUNC
// (progress_callback) is kept as a delegate.

using System;

namespace Tesseract.CCMain;

/// <summary>The monitor of the progress of a recognition (ocrclass.h: ETEXT_DESC).</summary>
internal sealed class ETEXT_DESC
{
    // ocrclass.h: CANCEL_FUNC. Returns true to cancel.
    internal delegate bool CancelFunc(object? cancel_this, int words);

    // ocrclass.h: PROGRESS_FUNC.
    internal delegate bool ProgressFunc(int progress, int left, int right, int top, int bottom);

    // ocrclass.h: PROGRESS_FUNC2. The monitor-aware progress callback.
    internal delegate bool ProgressFunc2(ETEXT_DESC monitor, int left, int right, int top, int bottom);

    // ocrclass.h: ETEXT_DESC::count, progress, more_to_come, ocr_alive, err_code.
    internal short count;
    internal short progress;
    internal sbyte more_to_come;
    internal volatile sbyte ocr_alive;
    internal sbyte err_code;

    // ocrclass.h: ETEXT_DESC::cancel, progress_callback, progress_callback2, cancel_this.
    internal CancelFunc? cancel;
    internal ProgressFunc? progress_callback;
    internal ProgressFunc2? progress_callback2;
    internal object? cancel_this;

    // ocrclass.h: ETEXT_DESC::end_time. A default value (zero ticks) means no deadline.
    private long end_time_ticks_;

    // ocrclass.h: ETEXT_DESC::ETEXT_DESC().
    internal ETEXT_DESC()
    {
        progress_callback2 = default_progress_func;
        end_time_ticks_ = 0;
    }

    // ocrclass.h: ETEXT_DESC::set_deadline_msecs.
    internal void set_deadline_msecs(int deadline_msecs)
    {
        if (deadline_msecs > 0)
        {
            end_time_ticks_ = System.Diagnostics.Stopwatch.GetTimestamp() +
                              deadline_msecs * (System.Diagnostics.Stopwatch.Frequency / 1000);
        }
    }

    // ocrclass.h: ETEXT_DESC::deadline_exceeded.
    internal bool deadline_exceeded()
    {
        if (end_time_ticks_ == 0)
        {
            return false;
        }
        return System.Diagnostics.Stopwatch.GetTimestamp() > end_time_ticks_;
    }

    // ocrclass.h: ETEXT_DESC::default_progress_func.
    private static bool default_progress_func(ETEXT_DESC ths, int left, int right, int top, int bottom)
    {
        if (ths.progress_callback != null)
        {
            return ths.progress_callback(ths.progress, left, right, top, bottom);
        }
        return true;
    }
}
