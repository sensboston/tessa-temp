// A hash of everything reachable from an object: all instance fields, also the private ones, through arrays, lists,
// dictionaries and nested objects. The shared-model tests take it before and after many recognitions: a changed hash
// means that something that must be read-only was written. Delegates and types are hashed by name only; every object
// is visited once (reference identity), so cycles and shared parts are fine.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Tesseract.Tests;

internal static class DeepHash
{
    internal static string Of(params object?[] roots)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (object? root in roots)
        {
            Visit(root, hash, seen);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    // The hash of the static fields of a type that are not constants.
    internal static string OfStatics(Type type)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach (FieldInfo f in type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
        {
            if (f.IsLiteral)
            {
                continue;
            }
            Add(hash, f.Name);
            Visit(f.GetValue(null), hash, seen);
        }
        return Convert.ToHexString(hash.GetHashAndReset());
    }

    private static void Add(IncrementalHash hash, string text)
    {
        hash.AppendData(System.Text.Encoding.UTF8.GetBytes(text));
        hash.AppendData(new byte[] { 0 });
    }

    private static void Visit(object? value, IncrementalHash hash, HashSet<object> seen)
    {
        if (value == null)
        {
            hash.AppendData(new byte[] { 0xFF });
            return;
        }
        Type type = value.GetType();
        if (type.IsPrimitive || value is decimal)
        {
            Span<byte> buffer = stackalloc byte[16];
            if (value is bool b)
            {
                buffer[0] = (byte)(b ? 1 : 0);
                hash.AppendData(buffer.Slice(0, 1));
            }
            else if (value is char c)
            {
                hash.AppendData(BitConverter.GetBytes(c));
            }
            else if (value is IntPtr || value is UIntPtr)
            {
                // Addresses are not content.
            }
            else
            {
                hash.AppendData(PrimitiveBytes(value));
            }
            return;
        }
        if (type.IsEnum)
        {
            hash.AppendData(PrimitiveBytes(Convert.ChangeType(value, Enum.GetUnderlyingType(type))));
            return;
        }
        if (value is string s)
        {
            Add(hash, s);
            return;
        }
        if (value is Type || value is Delegate || value is MemberInfo)
        {
            Add(hash, value is Delegate d ? d.Method.DeclaringType?.FullName + "." + d.Method.Name : type.FullName ?? string.Empty);
            return;
        }
        if (value is Array array)
        {
            if (!type.IsValueType && !seen.Add(value))
            {
                return;
            }
            Type? element = type.GetElementType();
            if (element != null && element.IsPrimitive && array.Rank == 1)
            {
                hash.AppendData(BitConverter.GetBytes(array.Length));
                hash.AppendData(PrimitiveArrayBytes(array));
                return;
            }
            hash.AppendData(BitConverter.GetBytes(array.Length));
            foreach (object? item in array)
            {
                Visit(item, hash, seen);
            }
            return;
        }
        if (!type.IsValueType && !seen.Add(value))
        {
            return;
        }
        Add(hash, type.FullName ?? string.Empty);
        if (value is IDictionary dictionary)
        {
            foreach (DictionaryEntry entry in dictionary)
            {
                Visit(entry.Key, hash, seen);
                Visit(entry.Value, hash, seen);
            }
        }
        else if (value is IEnumerable enumerable && !(value is string))
        {
            foreach (object? item in enumerable)
            {
                Visit(item, hash, seen);
            }
        }
        for (Type? t = type; t != null && t != typeof(object); t = t.BaseType)
        {
            foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                Add(hash, f.Name);
                Visit(f.GetValue(value), hash, seen);
            }
        }
    }

    private static byte[] PrimitiveBytes(object value)
    {
        return value switch
        {
            byte x => new[] { x },
            sbyte x => new[] { unchecked((byte)x) },
            short x => BitConverter.GetBytes(x),
            ushort x => BitConverter.GetBytes(x),
            int x => BitConverter.GetBytes(x),
            uint x => BitConverter.GetBytes(x),
            long x => BitConverter.GetBytes(x),
            ulong x => BitConverter.GetBytes(x),
            float x => BitConverter.GetBytes(x),
            double x => BitConverter.GetBytes(x),
            decimal x => BitConverter.GetBytes(decimal.ToDouble(x)),
            _ => Array.Empty<byte>(),
        };
    }

    private static byte[] PrimitiveArrayBytes(Array array)
    {
        Type element = array.GetType().GetElementType()!;
        if (element == typeof(bool) || element == typeof(char) || element == typeof(IntPtr) || element == typeof(UIntPtr))
        {
            var list = new List<byte>();
            foreach (object? item in array)
            {
                list.Add(item is bool b ? (byte)(b ? 1 : 0) : item is char c ? (byte)c : (byte)0);
            }
            return list.ToArray();
        }
        int size = Marshal.SizeOf(element);
        byte[] bytes = new byte[array.Length * size];
        Buffer.BlockCopy(array, 0, bytes, 0, bytes.Length);
        return bytes;
    }
}
