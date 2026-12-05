// Tests of Tesseract 5.5.5 networkscratch.h leases and networkio forward invariants.
using System;
using System.Buffers.Binary;
using Tesseract.CCUtil;
using Tesseract.Lstm;
// Tesseract.Lstm.Parallel (parallel.h, M1.5) hides System.Threading.Tasks.Parallel.
using Parallel = System.Threading.Tasks.Parallel;

namespace Tesseract.Tests.Lstm;

public sealed class NetworkScratchTests
{
    // networkscratch.h: Stack::Borrow/Return, including blocked slots and non-LIFO returns.
    [Fact]
    public void StackReturnsOutOfOrderAndReusesOnlyUnblockedSlots()
    {
        var pool = new NetworkScratch.Stack<NetworkIO>();
        var a = pool.Borrow();
        var b = pool.Borrow();
        var c = pool.Borrow();
        pool.Return(a);
        var d = pool.Borrow();
        Assert.NotSame(a, d);
        pool.Return(c);
        pool.Return(d);
        Assert.Same(c, pool.Borrow());
        pool.Return(c);
        pool.Return(b);
        Assert.Same(a, pool.Borrow());
        Assert.Same(b, pool.Borrow());
    }

    // networkscratch.h: Stack's mutex covers Borrow and Return across threads.
    [Fact]
    public void StackSupportsConcurrentBorrowAndReturn()
    {
        var pool = new NetworkScratch.Stack<NetworkIO>();
        Parallel.For(0, 16, _ =>
        {
            for (int j = 0; j < 100; ++j)
            {
                var item = pool.Borrow();
                item.Resize2d(false, 3, 4);
                item.f(0).Fill(j);
                Assert.Equal(j, item.f(0)[0]);
                pool.Return(item);
            }
        });
    }

    // networkscratch.h: IO mode-specific pools, lazy initialization and explicit return.
    [Fact]
    public void IOReusesStorageAndSeparatesFloatAndIntegerPools()
    {
        var scratch = new NetworkScratch { int_mode = true };
        var src = new NetworkIO();
        var map = new StrideMap();
        map.SetStride(new (int, int)[] { (2, 3) });
        src.ResizeToMap(true, map, 4);
        var first = new NetworkScratch.IO();
        first.Resize(src, 4, scratch);
        NetworkIO int_io = first.get;
        Assert.True(int_io.int_mode);
        first.Dispose();
        first.Dispose();
        var second = new NetworkScratch.IO(src, scratch);
        Assert.Same(int_io, second.get);
        second.Resize(src, 4, scratch);
        var floating = new NetworkScratch.IO();
        floating.ResizeFloat(src, 4, scratch);
        Assert.False(floating.get.int_mode);
        Assert.NotSame(int_io, floating.get);
        var temp = new NetworkScratch.IO();
        temp.Resize2d(false, 5, 7, scratch);
        Assert.Equal(5, temp.get.Width());
        Assert.Equal(7, temp.get.NumFeatures());
        temp.Dispose();
        floating.Dispose();
        second.Dispose();
    }

    // networkscratch.h: FloatVec::Init(size, reserve) and GradientStore::Init zeroing.
    [Fact]
    public void VectorAndMatrixLeasesRetainCapacityAndMatrixIsCleared()
    {
        var scratch = new NetworkScratch();
        var vector = new NetworkScratch.FloatVec(10, scratch);
        vector.get.Fill(17f);
        vector.Init(2, 12, scratch);
        Assert.Equal(12, vector.get.Length);
        vector.get.Fill(23f);
        vector.Dispose();
        var next = new NetworkScratch.FloatVec(12, scratch);
        Assert.Equal(23f, next.get[11]);
        next.Dispose();
        var store = new NetworkScratch.GradientStore();
        store.Init(3, 4, scratch);
        var array = store.get;
        array.Data.Fill(9f);
        store.Dispose();
        store.Init(2, 3, scratch);
        Assert.Same(array, store.get);
        foreach (float value in store.get.Data)
        {
            Assert.Equal(0f, value);
        }
        store.Dispose();
    }

    // networkio.cpp: all row operations are allocation-free after sizing/warmup.
    [Fact]
    public void TimeStepOperationsAndScratchReuseDoNotAllocate()
    {
        var scratch = new NetworkScratch();
        var io = new NetworkIO();
        io.Resize2d(false, 8, 16);
        var other = new NetworkIO();
        other.Resize2d(false, 8, 16);
        Span<float> values = stackalloc float[16];
        Span<int> maxes = stackalloc int[16];
        values.Fill(0.5f);
        maxes.Clear();
        // Warm up generic pool dictionaries, locks, capacities and lazy delegates.
        for (int j = 0; j < 100; ++j)
        {
            Exercise(scratch, io, other, values, maxes);
        }
        // A one-off runtime allocation (tiered JIT, runtime bookkeeping) can land in a single
        // measurement; an allocation by the port would repeat every iteration and show in every
        // round. So the smallest of three rounds must be zero.
        long smallest = long.MaxValue;
        for (int round = 0; round < 3; ++round)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int j = 0; j < 1000; ++j)
            {
                Exercise(scratch, io, other, values, maxes);
            }
            smallest = Math.Min(smallest, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, smallest);
    }

    // networkio.cpp and networkscratch.h: representative forward scratch and timestep sequence.
    private static void Exercise(NetworkScratch scratch, NetworkIO io, NetworkIO other, Span<float> values, Span<int> maxes)
    {
        var lease = new NetworkScratch.IO();
        lease.Resize2d(false, 8, 16, scratch);
        lease.Dispose();
        var vec = new NetworkScratch.FloatVec(16, scratch);
        vec.Dispose();
        io.WriteTimeStep(0, values);
        io.ReadTimeStep(0, values);
        io.AddTimeStep(0, values);
        io.CopyTimeStepFrom(1, io, 0);
        io.MaxpoolTimeStep(1, other, 0, maxes);
        io.ClipVector(0, 0.75f);
        io.FuncMultiply(other, 0, values, Functions.Tanh);
        io.ZeroTimeStep(0);
    }

    // static_shape.h: SetShape/DeSerialize including little-endian and truncated records.
    [Fact]
    public void StaticShapeDeserializesAllFieldsAndLossType()
    {
        var shape = new StaticShape();
        shape.SetShape(1, 2, 3, 4);
        Assert.Equal((1, 2, 3, 4), (shape.batch, shape.height, shape.width, shape.depth));
        byte[] bytes = new byte[20];
        for (int j = 0; j < 5; ++j)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(j * 4), j + 1);
        }
        var file = new TFile();
        Assert.True(file.Open(bytes));
        Assert.True(shape.DeSerialize(file));
        Assert.Equal((1, 2, 3, 4, (LossType)5), (shape.batch, shape.height, shape.width, shape.depth, shape.loss_type));
        for (int length = 0; length < 20; ++length)
        {
            Assert.True(file.Open(bytes.AsMemory(0, length)));
            Assert.False(shape.DeSerialize(file));
            Assert.Equal(LossType.LT_NONE, shape.loss_type);
        }
    }

    // ccstruct/matrix.h: GENERIC_2D_ARRAY::Resize/Clear/operator= retain the empty value.
    [Fact]
    public void MatrixClearAndCopyPreserveEmptyValueAndCapacity()
    {
        var a = new Generic2DArray<float>();
        a.Resize(2, 3, 7f);
        a.Data.Fill(9f);
        a.Clear();
        Assert.Equal(7f, a[1][2]);
        var b = new Generic2DArray<float>();
        b.CopyFrom(a);
        b.Data.Fill(11f);
        b.Clear();
        Assert.Equal(7f, b[1][2]);
        b.ResizeNoInit(1, 2);
        Assert.Equal(7f, b[0][1]);
        b.ResizeNoInit(-1, -1);
        Assert.Equal(1, b.Dim1);
        Assert.Equal(2, b.Dim2);
        var io = new NetworkIO();
        io.float_array.Resize(1, 1, 7f);
        io.Zero();
        Assert.Equal(0f, io.f(0)[0]);
    }

    // networkio.cpp: CopyAll only copies f_, while CopyPacking clears the tail at offset zero.
    [Fact]
    public void CopyAllAndPackingRetainNativeQuirks()
    {
        var a = new NetworkIO();
        var b = new NetworkIO();
        a.Resize2d(true, 1, 1);
        b.Resize2d(true, 1, 1);
        a.WriteTimeStep(0, new[] { 1f });
        b.WriteTimeStep(0, new[] { -1f });
        b.CopyAll(a);
        Assert.Equal(-127, (int)b.i(0)[0]);
        a.Resize2d(false, 1, 1);
        a.f(0)[0] = 7f;
        b.Resize2d(false, 2, 3);
        b.f(0).Fill(9f);
        b.f(1).Fill(9f);
        Assert.Equal(3, b.CopyPacking(a, 2));
        Assert.Equal(new[] { 9f, 9f, 7f }, b.f(0).ToArray());
        Assert.Equal(new[] { 0f, 9f, 9f }, b.f(1).ToArray());
        b.CopyWithNormalization(b, new NetworkIO());
        Assert.Equal(new[] { 0f, 0f, 0f }, b.f(0).ToArray());
    }

    // networkio.cpp: zero source normalization and decoder empty ranges/ties.
    [Fact]
    public void ZeroNormalizationAndDecoderBoundaries()
    {
        var a = new NetworkIO();
        var b = new NetworkIO();
        var c = new NetworkIO();
        a.Resize2d(false, 3, 3);
        b.Resize2d(false, 3, 3);
        c.Resize2d(false, 3, 3);
        a.Zero();
        b.f(0).Fill(7f);
        c.CopyWithNormalization(a, b);
        Assert.Equal(0f, c.Max());
        Assert.Equal(0f, new NetworkIO().Max());
        Assert.Equal(0f, new NetworkIO().MinOfMaxes());
        Assert.Equal(0, a.BestLabel(0, out float score));
        Assert.Equal(-20f, score);
        Assert.Equal(-1, a.BestChoiceOverRange(0, 0, -1, 2, out _, out _));
        a.ScoresOverRange(0, 0, 0, 2, out float rating, out float certainty);
        Assert.Equal(0f, rating);
        Assert.Equal(0f, certainty);
        Assert.Equal(-1, a.PositionOfBestMatch(new[] { 0, 1 }, 0, 1));
        Assert.Equal(0, a.PositionOfBestMatch(Array.Empty<int>(), 0, 3));
    }
}
