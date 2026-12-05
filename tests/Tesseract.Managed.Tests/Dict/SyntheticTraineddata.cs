// Test helper: a traineddata file from components (tessdatamanager.cpp: LoadMemBuffer
// layout): uint32 number of entries, one int64 offset per entry (-1 if the component is
// absent), then the component bytes in entry order.
using System;
using System.Collections.Generic;
using System.IO;
using Tesseract.CCUtil;

namespace Tesseract.Tests.Dict;

internal static class SyntheticTraineddata
{
    internal static byte[] Build(IReadOnlyDictionary<TessdataType, byte[]> components)
    {
        const int entries = (int)TessdataType.TESSDATA_NUM_ENTRIES;
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write((uint)entries);
        long offset = sizeof(uint) + entries * sizeof(long);
        for (var i = 0; i < entries; i++)
        {
            if (components.TryGetValue((TessdataType)i, out var data))
            {
                writer.Write(offset);
                offset += data.Length;
            }
            else
            {
                writer.Write(-1L);
            }
        }
        for (var i = 0; i < entries; i++)
        {
            if (components.TryGetValue((TessdataType)i, out var data))
            {
                writer.Write(data);
            }
        }
        writer.Flush();
        return stream.ToArray();
    }
}
