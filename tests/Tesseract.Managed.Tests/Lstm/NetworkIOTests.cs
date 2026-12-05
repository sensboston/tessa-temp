// Port of Tesseract 5.5.5 unittest/networkio_test.cc, all four test cases.
// SetupArray is replaced with the same row-major value formula, without TensorFlow.
using Tesseract.Lstm;
using static Tesseract.Lstm.FlexDimensions;

namespace Tesseract.Tests.Lstm;

public sealed class NetworkIOTests
{
    // networkio_test.cc: SetupNetworkIO and SetupArray.
    private static void SetupNetworkIO(NetworkIO nio)
    {
        var map = new StrideMap();
        map.SetStride(new (int, int)[] { (3, 4), (4, 5) });
        nio.ResizeToMap(true, map, 2);
        var index = new StrideMap.Index(map);
        do
        {
            int b = index.index(FD_BATCH);
            int value = (b == 0 ? 0 : 12) + index.index(FD_HEIGHT) * (b == 0 ? 4 : 5) + index.index(FD_WIDTH);
            nio.SetPixel(index.t, 0, 128 + value, 0f, 128f);
            nio.SetPixel(index.t, 1, 128 - value, 0f, 128f);
        } while (index.Increment());
    }

    // networkio_test.cc: shared value, zero padding, count and terminal position assertions.
    private static void Check(NetworkIO nio, int[] expected_values)
    {
        var index = new StrideMap.Index(nio.stride_map);
        int next_t = 0;
        int pos = 0;
        do
        {
            int t = index.t;
            Assert.Equal(expected_values[pos], (int)nio.i(t)[0]);
            Assert.Equal(-expected_values[pos], (int)nio.i(t)[1]);
            while (next_t < t)
            {
                Assert.Equal(0, (int)nio.i(next_t)[0]);
                Assert.Equal(0, (int)nio.i(next_t)[1]);
                ++next_t;
            }
            ++pos;
            ++next_t;
        } while (index.Increment());
        Assert.Equal(32, pos);
        Assert.Equal(40, next_t);
    }

    // networkio_test.cc: InitWithZeroFill.
    [Fact]
    public void InitWithZeroFill()
    {
        var nio = new NetworkIO();
        nio.Resize2d(true, 32, 2);
        for (int t = 0; t < nio.Width(); ++t)
        {
            nio.SetPixel(t, 0, 0, 0f, 128f);
            nio.SetPixel(t, 1, 0, 0f, 128f);
        }
        SetupNetworkIO(nio);
        nio.ZeroInvalidElements();
        Check(nio, new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31 });
    }

    // networkio_test.cc: CopyWithYReversal.
    [Fact]
    public void CopyWithYReversal()
    {
        var nio = new NetworkIO();
        SetupNetworkIO(nio);
        var copy = new NetworkIO();
        copy.CopyWithYReversal(nio);
        Check(copy, new[] { 8, 9, 10, 11, 4, 5, 6, 7, 0, 1, 2, 3, 27, 28, 29, 30, 31, 22, 23, 24, 25, 26, 17, 18, 19, 20, 21, 12, 13, 14, 15, 16 });
    }

    // networkio_test.cc: CopyWithXReversal.
    [Fact]
    public void CopyWithXReversal()
    {
        var nio = new NetworkIO();
        SetupNetworkIO(nio);
        var copy = new NetworkIO();
        copy.CopyWithXReversal(nio);
        Check(copy, new[] { 3, 2, 1, 0, 7, 6, 5, 4, 11, 10, 9, 8, 16, 15, 14, 13, 12, 21, 20, 19, 18, 17, 26, 25, 24, 23, 22, 31, 30, 29, 28, 27 });
    }

    // networkio_test.cc: CopyWithXYTranspose.
    [Fact]
    public void CopyWithXYTranspose()
    {
        var nio = new NetworkIO();
        SetupNetworkIO(nio);
        var copy = new NetworkIO();
        copy.CopyWithXYTranspose(nio);
        Check(copy, new[] { 0, 4, 8, 1, 5, 9, 2, 6, 10, 3, 7, 11, 12, 17, 22, 27, 13, 18, 23, 28, 14, 19, 24, 29, 15, 20, 25, 30, 16, 21, 26, 31 });
    }
}
