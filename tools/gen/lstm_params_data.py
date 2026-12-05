#!/usr/bin/env python3
# Generate C# parameter definitions for the LSTM-only build of Tesseract 5.5.5
# from the native `tessdump params` default dump and the pinned upstream source.
#
# Usage:
#   python3 tools/gen/lstm_params_data.py <params-default.txt> <upstream-root> <output.cs>
#
# Every parameter printed by `tessdump params` (name, default value and description)
# is matched against its defining macro in the upstream LSTM-only source list to
# recover its exact type (Int, Bool, String, Double), scope (Global vs Member),
# init flag (*_INIT_MEMBER), and exact default literal (for example 99999.99, which
# prints as 100000 under %.6g).

import os
import re
import struct
import sys


MACRO_NAMES = (
    "INT_VAR",
    "BOOL_VAR",
    "STRING_VAR",
    "double_VAR",
    "INT_MEMBER",
    "BOOL_MEMBER",
    "STRING_MEMBER",
    "double_MEMBER",
    "INT_INIT_MEMBER",
    "BOOL_INIT_MEMBER",
    "STRING_INIT_MEMBER",
    "double_INIT_MEMBER",
)


def get_cmake_list(text, name):
    match = re.search(r"set\(" + re.escape(name) + r"\s+(.*?)\)", text, re.DOTALL)
    if match is None:
        raise SystemExit("CMake list not found: " + name)
    return match.group(1).split()


def get_lstm_source_files(upstream_root):
    cmake_path = os.path.join(upstream_root, "cmake", "SourceLists.cmake")
    with open(cmake_path, "r", encoding="utf-8") as handle:
        text = handle.read()
    groups = [
        "TESSERACT_SRC_API",
        "TESSERACT_SRC_ARCH",
        "TESSERACT_SRC_CCMAIN",
        "TESSERACT_SRC_CCSTRUCT",
        "TESSERACT_SRC_CCUTIL",
        "TESSERACT_SRC_CLASSIFY",
        "TESSERACT_SRC_CUTIL",
        "TESSERACT_SRC_DICT",
        "TESSERACT_SRC_LSTM",
        "TESSERACT_SRC_TEXTORD",
        "TESSERACT_SRC_VIEWER",
        "TESSERACT_SRC_WORDREC",
    ]
    legacy = set(get_cmake_list(text, "TESSERACT_SRC_LEGACY"))
    files = []
    for group in groups:
        for rel_path in get_cmake_list(text, group):
            if rel_path not in legacy:
                files.append(rel_path)
    return files


def extract_macros(text):
    results = []
    pattern = re.compile(r"\b(" + "|".join(MACRO_NAMES) + r")\s*\(")
    pos = 0
    while True:
        match = pattern.search(text, pos)
        if match is None:
            break
        macro = match.group(1)
        idx = match.end()
        depth = 1
        args = []
        current = []
        in_string = False
        while idx < len(text) and depth > 0:
            ch = text[idx]
            if in_string:
                current.append(ch)
                if ch == "\\" and idx + 1 < len(text):
                    idx += 1
                    current.append(text[idx])
                elif ch == "\"":
                    in_string = False
            else:
                if ch == "\"":
                    in_string = True
                    current.append(ch)
                elif ch == "(":
                    depth += 1
                    current.append(ch)
                elif ch == ")":
                    depth -= 1
                    if depth > 0:
                        current.append(ch)
                elif ch == "," and depth == 1:
                    args.append("".join(current).strip())
                    current = []
                elif ch == "/" and idx + 1 < len(text) and text[idx + 1] == "/":
                    newline = text.find("\n", idx)
                    idx = newline if newline != -1 else len(text)
                    continue
                elif ch == "/" and idx + 1 < len(text) and text[idx + 1] == "*":
                    end_comment = text.find("*/", idx + 2)
                    idx = (end_comment + 1) if end_comment != -1 else len(text)
                    continue
                else:
                    current.append(ch)
            idx += 1
        if current:
            args.append("".join(current).strip())
        results.append((macro, args))
        pos = idx
    return results


def parse_cpp_string(expr):
    parts = re.findall(r"\"((?:\\.|[^\"\\])*)\"", expr)
    out = []
    for part in parts:
        i = 0
        while i < len(part):
            if part[i] == "\\" and i + 1 < len(part):
                nxt = part[i + 1]
                if nxt == "n":
                    out.append("\n")
                    i += 2
                elif nxt == "t":
                    out.append("\t")
                    i += 2
                elif nxt == "r":
                    out.append("\r")
                    i += 2
                elif nxt == "f":
                    out.append("\f")
                    i += 2
                elif nxt == "v":
                    out.append("\v")
                    i += 2
                elif nxt == "a":
                    out.append("\a")
                    i += 2
                elif nxt == "b":
                    out.append("\b")
                    i += 2
                elif nxt == "\\":
                    out.append("\\")
                    i += 2
                elif nxt == "\"":
                    out.append("\"")
                    i += 2
                elif nxt == "'":
                    out.append("'")
                    i += 2
                elif "0" <= nxt <= "7":
                    end = i + 1
                    while end < len(part) and end < i + 4 and "0" <= part[end] <= "7":
                        end += 1
                    out.append(chr(int(part[i + 1 : end], 8)))
                    i = end
                elif nxt == "x" and i + 2 < len(part):
                    end = i + 2
                    while end < len(part) and part[end] in "0123456789abcdefABCDEF":
                        end += 1
                    out.append(chr(int(part[i + 2 : end], 16)))
                    i = end
                else:
                    out.append(nxt)
                    i += 2
            else:
                out.append(part[i])
                i += 1
    return "".join(out)


def escape_csharp_string(value):
    out = ["\""]
    for ch in value:
        if ch == "\\":
            out.append("\\\\")
        elif ch == "\"":
            out.append("\\\"")
        elif ch == "\n":
            out.append("\\n")
        elif ch == "\r":
            out.append("\\r")
        elif ch == "\t":
            out.append("\\t")
        elif ord(ch) < 0x20 or ord(ch) == 0x7F:
            out.append("\\u%04x" % ord(ch))
        else:
            out.append(ch)
    out.append("\"")
    return "".join(out)


def eval_double_expr(expr):
    if expr == "1.0 / 64":
        return 1.0 / 64.0
    return float(expr)


def format_double_csharp(val):
    # Exact round-trip representation in C#.
    bits = struct.unpack("<Q", struct.pack("<d", val))[0]
    text = repr(val)
    if "." not in text and "e" not in text and "E" not in text:
        text += ".0"
    assert struct.unpack("<Q", struct.pack("<d", float(text)))[0] == bits
    return text


def main(argv):
    if len(argv) != 4:
        raise SystemExit("usage: lstm_params_data.py <params-default.txt> <upstream-root> <output.cs>")
    dump_path = argv[1]
    upstream_root = argv[2]
    output_path = argv[3]

    source_files = get_lstm_source_files(upstream_root)
    macro_map = {}
    for rel_path in source_files:
        full_path = os.path.join(upstream_root, rel_path)
        with open(full_path, "r", encoding="utf-8") as handle:
            code = handle.read()
        for macro, args in extract_macros(code):
            name = args[0]
            macro_map[name] = (macro, args, rel_path)

    with open(dump_path, "r", encoding="utf-8") as handle:
        raw_lines = [line.rstrip("\n") for line in handle]

    if not raw_lines or raw_lines[0] != "Tesseract parameters:":
        raise SystemExit("unexpected dump header in " + dump_path)

    entries = []
    for line in raw_lines[1:]:
        parts = line.split("\t")
        if len(parts) != 3:
            raise SystemExit("malformed dump line: " + repr(line))
        name, dump_val, dump_desc = parts
        if name not in macro_map:
            raise SystemExit("parameter not found in upstream source: " + name)
        macro, args, rel_path = macro_map[name]
        cpp_desc = parse_cpp_string(args[2])
        if cpp_desc != dump_desc:
            raise SystemExit("description mismatch for %s: %r != %r" % (name, cpp_desc, dump_desc))

        is_global = macro.endswith("_VAR")
        is_init = "_INIT_" in macro

        if macro.startswith("INT_"):
            kind = "Int"
            if name == "tessedit_ocr_engine_mode":
                # Constructor default in tesseractclass.cpp is OEM_DEFAULT (3);
                # init_tesseract_lang_data sets it to OEM_LSTM_ONLY (1) when
                # DISABLED_LEGACY_ENGINE is defined.
                int_val = 3
            else:
                int_val = int(dump_val)
            entries.append((kind, is_global, is_init, name, str(int_val), "false", "0.0", "\"\"", dump_desc, rel_path))
        elif macro.startswith("BOOL_"):
            kind = "Bool"
            if dump_val not in ("0", "1"):
                raise SystemExit("unexpected bool value for %s: %r" % (name, dump_val))
            bool_val = "true" if dump_val == "1" else "false"
            entries.append((kind, is_global, is_init, name, "0", bool_val, "0.0", "\"\"", dump_desc, rel_path))
        elif macro.startswith("STRING_"):
            kind = "String"
            if name == "dotproduct":
                # Constructor default in simddetect.cpp is "auto"; SIMDDetect::Update()
                # writes the active method ("generic") back before printing.
                str_val = "auto"
            else:
                str_val = parse_cpp_string(args[1])
                if str_val != dump_val:
                    raise SystemExit("string value mismatch for %s: %r != %r" % (name, str_val, dump_val))
            entries.append((kind, is_global, is_init, name, "0", "false", "0.0", escape_csharp_string(str_val), dump_desc, rel_path))
        elif macro.startswith("double_"):
            kind = "Double"
            dbl_val = eval_double_expr(args[1])
            entries.append((kind, is_global, is_init, name, "0", "false", format_double_csharp(dbl_val), "\"\"", dump_desc, rel_path))
        else:
            raise SystemExit("unknown macro: " + macro)

    global_count = sum(1 for item in entries if item[1])
    member_count = len(entries) - global_count

    lines = [
        "// Port of Tesseract 5.5.5 parameter table for the LSTM-only build.",
        "// Generated by tools/gen/lstm_params_data.py from `tessdump params` and upstream 5.5.5.",
        "// Do not edit by hand.",
        "",
        "namespace Tesseract.CCUtil;",
        "",
        "/// <summary>Parameter kind in the generated LSTM parameter catalog.</summary>",
        "internal enum LstmParamKind : byte",
        "{",
        "    Int = 0,",
        "    Bool = 1,",
        "    String = 2,",
        "    Double = 3,",
        "}",
        "",
        "/// <summary>Metadata and default value of one upstream parameter in the LSTM build.</summary>",
        "internal readonly struct LstmParamDefinition",
        "{",
        "    // Generated parameter definition constructor.",
        "    internal LstmParamDefinition(",
        "        LstmParamKind kind,",
        "        bool isGlobal,",
        "        bool isInit,",
        "        string name,",
        "        int intDefault,",
        "        bool boolDefault,",
        "        double doubleDefault,",
        "        string stringDefault,",
        "        string info,",
        "        string sourceFile)",
        "    {",
        "        Kind = kind;",
        "        IsGlobal = isGlobal;",
        "        IsInit = isInit;",
        "        Name = name;",
        "        IntDefault = intDefault;",
        "        BoolDefault = boolDefault;",
        "        DoubleDefault = doubleDefault;",
        "        StringDefault = stringDefault;",
        "        Info = info;",
        "        SourceFile = sourceFile;",
        "    }",
        "",
        "    internal LstmParamKind Kind { get; }",
        "    internal bool IsGlobal { get; }",
        "    internal bool IsInit { get; }",
        "    internal string Name { get; }",
        "    internal int IntDefault { get; }",
        "    internal bool BoolDefault { get; }",
        "    internal double DoubleDefault { get; }",
        "    internal string StringDefault { get; }",
        "    internal string Info { get; }",
        "    internal string SourceFile { get; }",
        "}",
        "",
        "/// <summary>All parameters printed by `tessdump params` in the LSTM-only build, in print order.</summary>",
        "internal static class LstmParamsData",
        "{",
        "    internal const int TotalCount = %d;" % len(entries),
        "    internal const int GlobalCount = %d;" % global_count,
        "    internal const int MemberCount = %d;" % member_count,
        "",
        "    internal static readonly LstmParamDefinition[] All =",
        "    {",
    ]

    for kind, is_global, is_init, name, int_v, bool_v, dbl_v, str_v, desc, rel_path in entries:
        lines.append(
            "        new LstmParamDefinition(LstmParamKind.%s, %s, %s, %s, %s, %s, %s, %s, %s, %s),"
            % (
                kind,
                "true" if is_global else "false",
                "true" if is_init else "false",
                escape_csharp_string(name),
                int_v,
                bool_v,
                dbl_v,
                str_v,
                escape_csharp_string(desc),
                escape_csharp_string(rel_path),
            )
        )

    lines.append("    };")
    lines.append("}")
    lines.append("")

    os.makedirs(os.path.dirname(output_path), exist_ok=True)
    with open(output_path, "w", encoding="utf-8", newline="\n") as handle:
        handle.write("\n".join(lines))
    print(
        "wrote %s with %d parameters (%d global, %d member)"
        % (output_path, len(entries), global_count, member_count)
    )


if __name__ == "__main__":
    main(sys.argv)
