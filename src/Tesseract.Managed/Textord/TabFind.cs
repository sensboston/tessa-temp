// Placeholder for the parts of Tesseract 5.5.5 src/textord/tabfind.{h,cpp} that the ColPartition
// family uses. TabFind itself is ported in M4.5.
//
// - WidthCallback is std::function<bool(int)> upstream.
// - WithinTestRegion is the debug-region test. It returns false here, so no debug branch runs.
// - DifferentSizes is the static function TabFind::DifferentSizes.

namespace Tesseract.Textord;

// tabfind.h: using WidthCallback = std::function<bool(int)>.
internal delegate bool WidthCallback(int width);

// tabfind.h: class TabFind (static members only, for now).
internal static class TabFind
{
    // tabfind.cpp: TabFind::WithinTestRegion. Debug regions are not supported, so this is always false.
    internal static bool WithinTestRegion(int debug_level, int xcoord, int ycoord)
    {
        return false;
    }

    // tabfind.cpp: TabFind::DifferentSizes.
    internal static bool DifferentSizes(int size1, int size2)
    {
        return size1 > size2 * 2 || size2 > size1 * 2;
    }
}
