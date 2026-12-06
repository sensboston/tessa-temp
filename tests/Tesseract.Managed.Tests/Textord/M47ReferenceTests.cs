// Differential tests for Tesseract 5.5.5 textord/ccnontextdetect and textlineprojection against
// tests/native/m47/harness.cpp. EquationDetectBase contains only an abstract contract in the native
// release; it has no non-debug runtime implementation to compare.
//
// The upstream textlineprojection_test.cc creates OCR words with Tesseract's trained-data/font
// rendering fixture and uses ScrollView diagnostics. The headless native reference instead records
// inputs generated from Textord::find_components on the corpus pages plus three deterministic
// synthetic layouts. This test ports the same EvaluateBox, BoxOutOfHTextline and
// DistanceOfBoxFromBox checks over those native-generated component boxes, including the rotated
// corpus page, and checks the full projection and non-text mask bit-for-bit.
//
// TESS_M47_EXPECTED names m47-expected.txt and TESS_M47_REFERENCE names its directory. In CI a
// missing reference is a failure; locally the test is skipped. TESS_BINARIZE_REFERENCE supplies
// method-0 binary pages from the shared thresholding reference.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Leptonica;
using Tesseract.CCStruct;
using Tesseract.CCUtil;
using Tesseract.Textord;
using Xunit.Abstractions;
using BLOBNBOX_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>.Iterator;
using BLOBNBOX_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOBNBOX>;
using BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>.Iterator;
using BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.BLOCK>;
using CCStructBase = Tesseract.CCStruct.CCStruct;
using Image = Tesseract.CCStruct.Image;
using TextordClass = Tesseract.Textord.Textord;
using TO_BLOCK_IT = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>.Iterator;
using TO_BLOCK_LIST = Tesseract.CCUtil.IntrusiveForwardList<Tesseract.CCStruct.TO_BLOCK>;

namespace Tesseract.Tests.Textord;

public sealed class M47ReferenceTests
{
    private const ulong kBasis = 14695981039346656037UL;
    private const ulong kPrime = 1099511628211UL;

    private readonly ITestOutputHelper output;

    public M47ReferenceTests(ITestOutputHelper output)
    {
        this.output = output;
    }

    private sealed class Engine
    {
        internal readonly LstmParams Params = new LstmParams();
        internal readonly CCStructBase Cc;
        internal readonly TextordClass Tx;

        internal Engine()
        {
            Cc = new CCStructBase(Params);
            Tx = new TextordClass(Cc);
        }
    }

    private sealed class CorpusPage
    {
        internal readonly Engine Engine;
        internal readonly BLOCK_LIST Blocks = new BLOCK_LIST();
        internal readonly TO_BLOCK_LIST ToBlocks = new TO_BLOCK_LIST();
        internal readonly TO_BLOCK Block;

        internal CorpusPage(Pix bin)
        {
            Engine = new Engine();
            BLOCK_IT blockIt = new BLOCK_IT(Blocks);
            blockIt.AddToEnd(new BLOCK("", true, 0, 0, 0, 0, (short)bin.Width, (short)bin.Height));
            Engine.Tx.find_components(new Image(bin), Blocks, ToBlocks);
            TO_BLOCK_IT toBlockIt = new TO_BLOCK_IT(ToBlocks);
            toBlockIt.MarkCyclePt();
            if (toBlockIt.CycledList())
            {
                throw new InvalidDataException("find_components returned no TO_BLOCK.");
            }
            Block = toBlockIt.Data();
        }
    }

    private static string N(long value) => value.ToString(CultureInfo.InvariantCulture);

    private static string B(bool value) => value ? "1" : "0";

    private static string Hex64(ulong value) => value.ToString("x16", CultureInfo.InvariantCulture);

    private static void Mix(ref ulong hash, long value)
    {
        unchecked
        {
            hash ^= (ulong)value;
            hash *= kPrime;
        }
    }

    private static string BoxText(TBOX box)
    {
        return N(box.left()) + "," + N(box.bottom()) + "," + N(box.right()) + "," + N(box.top());
    }

    private static TBOX MakeBox(int left, int bottom, int right, int top)
    {
        return new TBOX((short)left, (short)bottom, (short)right, (short)top);
    }

    private static List<BLOBNBOX> ListToVector(BLOBNBOX_LIST list)
    {
        List<BLOBNBOX> result = new List<BLOBNBOX>();
        BLOBNBOX_IT it = new BLOBNBOX_IT(list);
        for (it.MarkCyclePt(); !it.CycledList(); it.Forward())
        {
            result.Add(it.Data());
        }
        return result;
    }

    private static List<BLOBNBOX> CollectAll(TO_BLOCK block)
    {
        List<BLOBNBOX> result = new List<BLOBNBOX>();
        result.AddRange(ListToVector(block.small_blobs));
        result.AddRange(ListToVector(block.noise_blobs));
        result.AddRange(ListToVector(block.blobs));
        result.AddRange(ListToVector(block.large_blobs));
        return result;
    }

    private static List<BLOBNBOX> CollectProjectionBlobs(TO_BLOCK block)
    {
        List<BLOBNBOX> result = ListToVector(block.blobs);
        result.AddRange(ListToVector(block.large_blobs));
        return result;
    }

    private static BLOBNBOX MakeBlob(TBOX box)
    {
        return new BLOBNBOX(C_BLOB.FakeBlob(box));
    }

    private static void AppendBlob(BLOBNBOX_LIST list, TBOX box)
    {
        new BLOBNBOX_IT(list).AddToEnd(MakeBlob(box));
    }

    private static TO_BLOCK MakeSynthetic(string name, out int width, out int height)
    {
        TO_BLOCK block = new TO_BLOCK();
        if (name == "synthetic/sparse")
        {
            width = 400;
            height = 300;
            for (int i = 0; i < 16; ++i)
            {
                int left = 20 + (i % 8) * 42;
                int bottom = 25 + (i / 8) * 70;
                AppendBlob(block.small_blobs, MakeBox(left, bottom, left + 4, bottom + 5));
            }
            for (int i = 0; i < 8; ++i)
            {
                int left = 28 + (i % 4) * 82;
                int bottom = 185 + (i / 4) * 38;
                AppendBlob(block.noise_blobs, MakeBox(left, bottom, left + 2, bottom + 3));
            }
            for (int i = 0; i < 12; ++i)
            {
                int left = 24 + (i % 6) * 58;
                int bottom = 70 + (i / 6) * 105;
                AppendBlob(block.blobs, MakeBox(left, bottom, left + 24 + i % 4, bottom + 28));
            }
            for (int i = 0; i < 3; ++i)
            {
                int left = 75 + i * 105;
                AppendBlob(block.large_blobs, MakeBox(left, 230, left + 70, 288));
            }
            return block;
        }

        width = 500;
        height = 400;
        for (int gy = 0; gy < 3; ++gy)
        {
            for (int gx = 0; gx < 3; ++gx)
            {
                for (int j = 0; j < 6; ++j)
                {
                    int left = 105 + gx * 50 + (j % 3) * 7;
                    int bottom = 105 + gy * 50 + (j / 3) * 8;
                    BLOBNBOX_LIST list = j % 3 == 0 ? block.noise_blobs : block.small_blobs;
                    AppendBlob(list, MakeBox(left, bottom, left + 3, bottom + 3));
                }
            }
        }
        for (int i = 0; i < 8; ++i)
        {
            int left = 116 + (i % 4) * 38;
            int bottom = 118 + (i / 4) * 58;
            AppendBlob(block.blobs, MakeBox(left, bottom, left + 30, bottom + 34));
        }
        AppendBlob(block.large_blobs, MakeBox(95, 92, 244, 246));
        AppendBlob(block.large_blobs, MakeBox(260, 210, 332, 284));
        return block;
    }

    // Sets deterministic good-neighbour flags for the non-text detector input.
    private static void PrepareNonTextState(TO_BLOCK block, int width)
    {
        List<BLOBNBOX> blobs = CollectAll(block);
        foreach (BLOBNBOX blob in blobs)
        {
            blob.ClearNeighbours();
            blob.set_horz_possible(false);
            blob.set_vert_possible(false);
            blob.set_left_rule(0);
            blob.set_right_rule(width);
        }
        for (int i = 0; i + 1 < blobs.Count; i += 2)
        {
            bool good = i % 4 == 0;
            blobs[i].set_neighbour(BlobNeighbourDir.BND_RIGHT, blobs[i + 1], good);
            blobs[i + 1].set_neighbour(BlobNeighbourDir.BND_LEFT, blobs[i], good);
        }
        for (int i = 0; i + 2 < blobs.Count; i += 4)
        {
            bool good = i % 8 == 0;
            blobs[i].set_neighbour(BlobNeighbourDir.BND_ABOVE, blobs[i + 2], good);
            blobs[i + 2].set_neighbour(BlobNeighbourDir.BND_BELOW, blobs[i], good);
        }
    }

    // Sets deterministic orientation, neighbour and tab-rule state for projection inputs.
    private static void PrepareProjectionState(TO_BLOCK block, int width)
    {
        List<BLOBNBOX> blobs = CollectProjectionBlobs(block);
        for (int i = 0; i < blobs.Count; ++i)
        {
            BLOBNBOX blob = blobs[i];
            blob.ClearNeighbours();
            int state = i % 4;
            blob.set_horz_possible(state == 0 || state == 2);
            blob.set_vert_possible(state == 1 || state == 2);
            blob.set_left_rule(0);
            blob.set_right_rule(width);
        }
        for (int i = 0; i + 1 < blobs.Count; i += 2)
        {
            bool good = i % 4 == 0;
            blobs[i].set_neighbour(BlobNeighbourDir.BND_RIGHT, blobs[i + 1], good);
            blobs[i + 1].set_neighbour(BlobNeighbourDir.BND_LEFT, blobs[i], good);
        }
        for (int i = 0; i + 2 < blobs.Count; i += 3)
        {
            bool good = i % 6 == 0;
            blobs[i].set_neighbour(BlobNeighbourDir.BND_ABOVE, blobs[i + 2], good);
            blobs[i + 2].set_neighbour(BlobNeighbourDir.BND_BELOW, blobs[i], good);
        }
    }

    private static int PhotoMode(string name, int pageIndex)
    {
        if (name == "synthetic/sparse" || name == "synthetic/dense")
        {
            return 0;
        }
        if (name == "synthetic/photo")
        {
            return 2;
        }
        return pageIndex % 3;
    }

    private static Image MakePhotoMap(int width, int height, int mode)
    {
        Pix pix = Pix.Create(width, height, 1);
        if (mode == 1)
        {
            int left = width / 4;
            int top = height / 4;
            int rectWidth = Math.Max(1, width / 8);
            int rectHeight = Math.Max(1, height / 8);
            pix.Rasterop(left, top, rectWidth, rectHeight, L.PIX_SET, null, 0, 0);
        }
        else if (mode == 2)
        {
            int left = width / 5;
            int top = height / 5;
            int right = 4 * width / 5;
            int bottom = 4 * height / 5;
            pix.Rasterop(left, top, right - left, bottom - top, L.PIX_SET, null, 0, 0);
        }
        return new Image(pix);
    }

    private static int IdOf(Dictionary<BLOBNBOX, int> ids, BLOBNBOX? blob)
    {
        if (blob == null)
        {
            return -1;
        }
        return ids.TryGetValue(blob, out int id) ? id : -2;
    }

    private static ulong PixHash(Pix pix)
    {
        ulong hash = kBasis;
        for (int y = 0; y < pix.Height; ++y)
        {
            for (int x = 0; x < pix.Width; ++x)
            {
                pix.GetPixel(x, y, out uint value);
                Mix(ref hash, value);
            }
        }
        return hash;
    }

    private static string CategoryOf(TO_BLOCK block, BLOBNBOX target)
    {
        if (ListToVector(block.noise_blobs).Contains(target))
        {
            return "noise";
        }
        if (ListToVector(block.small_blobs).Contains(target))
        {
            return "small";
        }
        if (ListToVector(block.blobs).Contains(target))
        {
            return "medium";
        }
        if (ListToVector(block.large_blobs).Contains(target))
        {
            return "large";
        }
        return "gone";
    }

    private static void EmitBlobState(List<string> output, TO_BLOCK block, List<BLOBNBOX> original,
                                      Dictionary<BLOBNBOX, int> ids)
    {
        for (int i = 0; i < original.Count; ++i)
        {
            BLOBNBOX blob = original[i];
            TBOX box = blob.bounding_box();
            string line = "B " + N(i) + " " + CategoryOf(block, blob) + " " + B(blob.cblob() != null) + " " + BoxText(box);
            for (int direction = 0; direction < (int)BlobNeighbourDir.BND_COUNT; ++direction)
            {
                line += " " + N(IdOf(ids, blob.neighbour((BlobNeighbourDir)direction)));
            }
            output.Add(line);
        }
    }

    private static void EmitProjection(List<string> output, TO_BLOCK block, int width, int height,
                                       Image nontextMap, Dictionary<BLOBNBOX, int> ids)
    {
        PrepareProjectionState(block, width);
        TextlineProjection projection = new TextlineProjection(300);
        FCOORD rotation = new FCOORD(1.0f, 0.0f);
        projection.ConstructProjection(block, rotation, nontextMap);
        Pix projectionPix = projection.pix_!.Pix!;
        int scale = Helpers.IntCastRounded(300 / 100.0);
        if (scale < 1)
        {
            scale = 1;
        }
        int xOrigin = -4 * scale;
        int yOrigin = height + 4 * scale;
        output.Add("PROJ " + N(projectionPix.Width) + " " + N(projectionPix.Height) + " " + N(scale) + " " +
                   N(xOrigin) + " " + N(yOrigin) + " " + Hex64(PixHash(projectionPix)));

        List<BLOBNBOX> blobs = CollectProjectionBlobs(block);
        for (int i = 0; i < blobs.Count; ++i)
        {
            BLOBNBOX blob = blobs[i];
            TBOX box = blob.bounding_box();
            TBOX other = i + 1 < blobs.Count ? blobs[i + 1].bounding_box() : box;
            int value = projection.EvaluateBox(box, null, false);
            bool outside = projection.BoxOutOfHTextline(box, null, false);
            int horizontalDistance = projection.DistanceOfBoxFromBox(box, other, true, null, false);
            int verticalDistance = projection.DistanceOfBoxFromBox(box, other, false, null, false);
            output.Add("M " + N(IdOf(ids, blob)) + " " + BoxText(box) + " " + N(value) + " " + B(outside) + " " +
                       N(horizontalDistance) + " " + N(verticalDistance));
        }

        List<BLOBNBOX> mediumBefore = ListToVector(block.blobs);
        List<BLOBNBOX> smallBefore = ListToVector(block.small_blobs);
        projection.MoveNonTextlineBlobs(block.blobs, block.noise_blobs);
        projection.MoveNonTextlineBlobs(block.small_blobs, block.noise_blobs);
        List<BLOBNBOX> mediumAfter = ListToVector(block.blobs);
        List<BLOBNBOX> smallAfter = ListToVector(block.small_blobs);
        List<int> movedMedium = new List<int>();
        List<int> movedSmall = new List<int>();
        foreach (BLOBNBOX blob in mediumBefore)
        {
            if (!mediumAfter.Contains(blob))
            {
                movedMedium.Add(IdOf(ids, blob));
            }
        }
        foreach (BLOBNBOX blob in smallBefore)
        {
            if (!smallAfter.Contains(blob))
            {
                movedSmall.Add(IdOf(ids, blob));
            }
        }
        string moveLine = "MOVE " + N(movedMedium.Count);
        foreach (int id in movedMedium)
        {
            moveLine += " " + N(id);
        }
        moveLine += " " + N(movedSmall.Count);
        foreach (int id in movedSmall)
        {
            moveLine += " " + N(id);
        }
        output.Add(moveLine);
    }

    private static void RunCase(List<string> output, string name, int width, int height, TO_BLOCK block, int mode)
    {
        List<BLOBNBOX> original = CollectAll(block);
        Dictionary<BLOBNBOX, int> ids = new Dictionary<BLOBNBOX, int>();
        for (int i = 0; i < original.Count; ++i)
        {
            ids[original[i]] = i;
        }
        PrepareNonTextState(block, width);
        Image photoMap = MakePhotoMap(width, height, mode);
        CCNonTextDetect detector = new CCNonTextDetect(50, new ICOORD(0, 0), new ICOORD((short)width, (short)height));
        Image nontextMask = detector.ComputeNonTextMask(false, photoMap, block);

        output.Add("CASE " + name + " " + N(width) + " " + N(height) + " " + N(original.Count) + " " + N(mode));
        Pix maskPix = nontextMask.Pix!;
        output.Add("CCMASK " + N(maskPix.Width) + " " + N(maskPix.Height) + " " + Hex64(PixHash(maskPix)));
        EmitBlobState(output, block, original, ids);
        EmitProjection(output, block, width, height, nontextMask, ids);
        output.Add("ENDCASE");
    }

    private static bool IsCi()
    {
        return string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
    }

    private bool TryGetEnvironment(out string reference, out string expectedPath, out string binarize)
    {
        reference = Environment.GetEnvironmentVariable("TESS_M47_REFERENCE") ?? string.Empty;
        string? expectedFile = Environment.GetEnvironmentVariable("TESS_M47_EXPECTED");
        expectedPath = string.IsNullOrWhiteSpace(expectedFile) ? Path.Combine(reference, "m47-expected.txt") : expectedFile;
        binarize = Environment.GetEnvironmentVariable("TESS_BINARIZE_REFERENCE") ?? string.Empty;
        if (string.IsNullOrWhiteSpace(reference) || string.IsNullOrWhiteSpace(binarize))
        {
            Assert.False(IsCi(), "TESS_M47_REFERENCE and TESS_BINARIZE_REFERENCE are required in CI.");
            output.WriteLine("The m47 reference is not available; the check is skipped locally.");
            return false;
        }
        Assert.True(File.Exists(expectedPath), "Missing " + expectedPath);
        Assert.True(Directory.Exists(binarize), "Missing binarized corpus reference " + binarize);
        return true;
    }

    [Fact]
    public void CCNonTextDetectAndTextlineProjectionMatchNative()
    {
        if (!TryGetEnvironment(out _, out string expectedPath, out string binarize))
        {
            return;
        }

        List<string> actual = new List<string> { "M47 1" };
        int cases = 0;
        foreach (string name in new[] { "synthetic/sparse", "synthetic/dense", "synthetic/photo" })
        {
            TO_BLOCK block = MakeSynthetic(name, out int width, out int height);
            RunCase(actual, name, width, height, block, PhotoMode(name, 0));
            cases++;
        }

        List<string> names = new List<string>();
        foreach (string path in Directory.GetFiles(binarize, "*.pnm"))
        {
            string name = Path.GetFileName(path);
            if (name.StartsWith("pages__", StringComparison.Ordinal) &&
                name.EndsWith("__0.pnm", StringComparison.Ordinal))
            {
                names.Add(name);
            }
        }
        names.Sort(StringComparer.Ordinal);
        Assert.Equal(7, names.Count);
        for (int i = 0; i < names.Count; ++i)
        {
            Pix bin = Pix.Read(Path.Combine(binarize, names[i]));
            Assert.Equal(1, bin.Depth);
            CorpusPage page = new CorpusPage(bin);
            RunCase(actual, "binarize/" + names[i], bin.Width, bin.Height, page.Block, PhotoMode("binarize/" + names[i], i));
            cases++;
        }
        actual.Add("END " + N(cases));

        string[] expected = File.ReadAllLines(expectedPath);
        int common = Math.Min(expected.Length, actual.Count);
        for (int i = 0; i < common; ++i)
        {
            if (!string.Equals(expected[i], actual[i], StringComparison.Ordinal))
            {
                Assert.True(false, "line " + (i + 1) + " differs.\nexpected: " + expected[i] + "\nactual:   " + actual[i]);
            }
        }
        Assert.Equal(expected.Length, actual.Count);
        Assert.Equal(10, cases);
        output.WriteLine("M47 reference cases: " + cases);
    }

    [Fact]
    public void PartitionMethodsAreDeferredUntilM48()
    {
        TextlineProjection projection = new TextlineProjection(300);
        TBOX box = new TBOX();
        ColPartition partition = new ColPartition();
        NotImplementedException distance = Assert.Throws<NotImplementedException>(
            () => projection.DistanceOfBoxFromPartition(box, partition, null, false));
        NotImplementedException evaluate = Assert.Throws<NotImplementedException>(
            () => projection.EvaluateColPartition(partition, null, false));
        Assert.Equal("M4.8", distance.Message);
        Assert.Equal("M4.8", evaluate.Message);
    }
}
