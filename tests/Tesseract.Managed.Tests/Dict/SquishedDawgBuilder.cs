// Test helper: writes the squished dawg format (dawg.cpp: SquishedDawg::write_squished_dawg
// layout, read by read_squished_dawg) for a small word list, without reduction. The library
// does not port the writer (it is a training path), so the tests build the bytes themselves.
//
// Layout: int16 magic 42, uint32 unicharset size, uint32 number of edges, then one uint64
// record per edge: unichar id in the low bits, 3 flag bits (marker = last edge of a node,
// direction = 2, end of word = 4) and the index of the first edge of the next node above them.
// Node 0 is the root and starts at edge 0; a child without children points to node 0.
using System;
using System.Collections.Generic;
using System.IO;
using Tesseract.CCStruct;
using Tesseract.Dict;

namespace Tesseract.Tests.Dict;

internal static class SquishedDawgBuilder
{
    private sealed class Node
    {
        internal readonly SortedDictionary<int, Node> Children = new SortedDictionary<int, Node>();
        internal bool WordEnd;
        internal int Start;
    }

    internal static int FlagStartBit(int unicharsetSize)
    {
        var bits = 0;
        var n = (uint)unicharsetSize;
        while (n > 0)
        {
            n >>= 1;
            ++bits;
        }
        return bits;
    }

    // Builds the bytes for the given words (arrays of unichar ids).
    internal static byte[] Build(IEnumerable<int[]> words, int unicharsetSize, bool bigEndian = false)
    {
        var root = new Node();
        foreach (var word in words)
        {
            var node = root;
            foreach (var id in word)
            {
                if (!node.Children.TryGetValue(id, out var child))
                {
                    child = new Node();
                    node.Children[id] = child;
                }
                node = child;
            }
            node.WordEnd = true;
        }

        // Assign the start edge of every node that has children, breadth first.
        var order = new List<Node> { root };
        var next = 0;
        for (var i = 0; i < order.Count; i++)
        {
            order[i].Start = next;
            next += order[i].Children.Count;
            foreach (var child in order[i].Children.Values)
            {
                if (child.Children.Count > 0)
                {
                    order.Add(child);
                }
            }
        }

        var fsb = FlagStartBit(unicharsetSize);
        var edges = new List<ulong>();
        foreach (var node in order)
        {
            var count = 0;
            foreach (var pair in node.Children)
            {
                count++;
                ulong flags = 0;
                if (count == node.Children.Count)
                {
                    flags |= 1;
                }
                if (pair.Value.WordEnd)
                {
                    flags |= 4;
                }
                var nextNode = pair.Value.Children.Count > 0 ? (ulong)pair.Value.Start : 0UL;
                edges.Add((nextNode << (fsb + 3)) | (flags << fsb) | (uint)pair.Key);
            }
        }
        return Serialize(42, (uint)unicharsetSize, edges, bigEndian);
    }

    // The header and edge records as bytes.
    internal static byte[] Serialize(short magic, uint unicharsetSize, IReadOnlyList<ulong> edges, bool bigEndian = false, uint? declaredEdges = null)
    {
        using var stream = new MemoryStream();
        void Write(ulong value, int size)
        {
            for (var i = 0; i < size; i++)
            {
                var shift = bigEndian ? (size - 1 - i) * 8 : i * 8;
                stream.WriteByte((byte)(value >> shift));
            }
        }
        Write((ushort)magic, 2);
        Write(unicharsetSize, 4);
        Write(declaredEdges ?? (uint)edges.Count, 4);
        foreach (var edge in edges)
        {
            Write(edge, 8);
        }
        return stream.ToArray();
    }
}
