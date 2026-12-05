// Unit and differential tests for M0.9: ccutil/params, LstmParamsData, config
// file reading, %.6g double formatting, and byte-for-byte parity with native
// `tessdump params` across all corpus languages, all 27 upstream configs, and
// all 6 upstream tessconfigs.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Tesseract.CCUtil;
using Xunit.Abstractions;

namespace Tesseract.Tests.CCUtil;

// Shares the TessLog sink with the dictionary tests, so they must not run in parallel.
[Collection("TessLog")]
public sealed class ParamsTests
{
    private readonly ITestOutputHelper output;

    public ParamsTests(ITestOutputHelper output) => this.output = output;

    // LstmParamsData.cs: 487 parameters (155 global + 332 member), per-instance isolation.
    [Fact]
    public void LstmCatalogHasExpectedCountsAndPerInstanceIsolation()
    {
        Assert.Equal(487, LstmParamsData.TotalCount);
        Assert.Equal(155, LstmParamsData.GlobalCount);
        Assert.Equal(332, LstmParamsData.MemberCount);
        Assert.Equal(487, LstmParamsData.All.Length);

        var p1 = new LstmParams();
        var p2 = new LstmParams();

        Assert.Equal(33, p1.GlobalParams.IntParams.Count);
        Assert.Equal(61, p1.GlobalParams.BoolParams.Count);
        Assert.Equal(3, p1.GlobalParams.StringParams.Count);
        Assert.Equal(58, p1.GlobalParams.DoubleParams.Count);

        Assert.Equal(63, p1.MemberParams.IntParams.Count);
        Assert.Equal(136, p1.MemberParams.BoolParams.Count);
        Assert.Equal(23, p1.MemberParams.StringParams.Count);
        Assert.Equal(110, p1.MemberParams.DoubleParams.Count);

        // Mutating a former global (*_VAR) or member (*_MEMBER) parameter on p1
        // must not affect p2 (docs/ARCHITECTURE.md section 5).
        Assert.True(p1.SetVariable("log_level", "2"));
        Assert.True(p1.SetVariable("tessedit_pageseg_mode", "7"));
        Assert.True(p1.SetVariable("tessedit_char_whitelist", "0123456789"));
        Assert.True(p1.SetVariable("textord_noise_hfract", "0.25"));

        Assert.True(p1.GetIntVariable("log_level", out int log1));
        Assert.True(p2.GetIntVariable("log_level", out int log2));
        Assert.Equal(2, log1);
        Assert.Equal(int.MaxValue, log2);

        Assert.True(p1.GetIntVariable("tessedit_pageseg_mode", out int psm1));
        Assert.True(p2.GetIntVariable("tessedit_pageseg_mode", out int psm2));
        Assert.Equal(7, psm1);
        Assert.Equal(6, psm2);

        Assert.Equal("0123456789", p1.GetStringVariable("tessedit_char_whitelist"));
        Assert.Equal(string.Empty, p2.GetStringVariable("tessedit_char_whitelist"));

        Assert.True(p1.GetDoubleVariable("textord_noise_hfract", out double h1));
        Assert.True(p2.GetDoubleVariable("textord_noise_hfract", out double h2));
        Assert.Equal(0.25, h1);
        Assert.Equal(0.015625, h2);

        // ResetToDefaults restores both global and member parameters.
        p1.ResetToDefaults();
        Assert.True(p1.GetIntVariable("log_level", out log1));
        Assert.Equal(int.MaxValue, log1);
        Assert.Equal(string.Empty, p1.GetStringVariable("tessedit_char_whitelist"));
    }

    // params.h / params.cpp: lookup order (global first, then member), ResetFrom, Dispose/RemoveParam.
    [Fact]
    public void FindParamSearchesGlobalBeforeMemberAndSupportsLifecycle()
    {
        var gv = new ParamsVectors();
        var mv = new ParamsVectors();

        using var gInt = new IntParam(10, "dup_int", "global dup", false, gv);
        using var mInt = new IntParam(20, "dup_int", "member dup", false, mv);
        using var mOnly = new IntParam(30, "mem_only", "member only", false, mv);

        IntParam? foundDup = ParamUtils.FindParam("dup_int", gv.IntParams, mv.IntParams);
        Assert.Same(gInt, foundDup);

        Assert.True(ParamUtils.SetParam("dup_int", "99", SetParamConstraint.None, gv, mv));
        Assert.Equal(99, gInt.Value);
        Assert.Equal(20, mInt.Value);

        Assert.True(ParamUtils.GetParamAsString("dup_int", gv, mv, out string val));
        Assert.Equal("99", val);

        // ResetFrom copies value from matching parameter in source vector.
        mInt.ResetFrom(gv);
        Assert.Equal(99, mInt.Value);

        // Disposing gInt removes it from gv, so subsequent lookup finds mInt.
        gInt.Dispose();
        Assert.Same(mInt, ParamUtils.FindParam("dup_int", gv.IntParams, mv.IntParams));
    }

    // params.cpp: FormatClassicDouble edge cases (0, -0, halfway tie-to-even, fixed vs scientific).
    [Fact]
    public void FormatClassicDoubleMatchesGlibcPrintfG6()
    {
        Assert.Equal("0", ParamUtils.FormatClassicDouble(0.0));
        Assert.Equal("-0", ParamUtils.FormatClassicDouble(-0.0));
        Assert.Equal("inf", ParamUtils.FormatClassicDouble(double.PositiveInfinity));
        Assert.Equal("-inf", ParamUtils.FormatClassicDouble(double.NegativeInfinity));
        Assert.Equal("nan", ParamUtils.FormatClassicDouble(BitConverter.Int64BitsToDouble(0x7FF8000000000000L)));
        Assert.Equal("-nan", ParamUtils.FormatClassicDouble(BitConverter.Int64BitsToDouble(unchecked((long)0xFFF8000000000000UL))));

        Assert.Equal("100000", ParamUtils.FormatClassicDouble(99999.99));
        Assert.Equal("0.015625", ParamUtils.FormatClassicDouble(1.0 / 64.0));
        Assert.Equal("0.0001", ParamUtils.FormatClassicDouble(1e-4));
        Assert.Equal("9.99999e-05", ParamUtils.FormatClassicDouble(9.99999e-5));
        Assert.Equal("0.0001", ParamUtils.FormatClassicDouble(9.999999e-5));
        Assert.Equal("1e-05", ParamUtils.FormatClassicDouble(1e-5));
        Assert.Equal("999999", ParamUtils.FormatClassicDouble(999999.0));
        Assert.Equal("1e+06", ParamUtils.FormatClassicDouble(999999.5));
        Assert.Equal("1.79769e+308", ParamUtils.FormatClassicDouble(double.MaxValue));
        Assert.Equal("2.22507e-308", ParamUtils.FormatClassicDouble(2.2250738585072014e-308));
        Assert.Equal("4.94066e-324", ParamUtils.FormatClassicDouble(double.Epsilon));
    }

    // params.cpp: SetParam unknown name, invalid int/bool/double values, and SET_PARAM_CONSTRAINT_*.
    [Fact]
    public void SetParamConstraintsAndInvalidValuesMatchUpstream()
    {
        var gv = new ParamsVectors();
        var mv = new ParamsVectors();

        var pInt = new IntParam(50, "my_int", "desc", false, mv);
        var pBool = new BoolParam(true, "my_bool", "desc", false, mv);
        var pDbl = new DoubleParam(2.5, "my_dbl", "desc", false, mv);
        var pStr = new StringParam("abc", "my_str", "desc", false, mv);
        var pInit = new IntParam(5, "init_only", "desc", true, mv);
        var pDbg = new IntParam(5, "debug_level_x", "desc", false, mv);
        var pDisp = new IntParam(5, "wordrec_display_y", "desc", false, mv);
        var pInitDbg = new IntParam(5, "ambigs_debug_z", "desc", true, mv);

        // Unknown parameter returns false.
        Assert.False(ParamUtils.SetParam("unknown_param", "1", SetParamConstraint.None, gv, mv));

        // Empty value sets StringParam to "" and returns true, but returns false for non-string params.
        Assert.True(ParamUtils.SetParam("my_str", "", SetParamConstraint.None, gv, mv));
        Assert.Equal("", pStr.CStr());
        Assert.False(ParamUtils.SetParam("my_int", "", SetParamConstraint.None, gv, mv));
        Assert.Equal(50, pInt.Value);

        // Whitespace-only value returns true when param exists, leaving int/bool/double unchanged!
        Assert.True(ParamUtils.SetParam("my_int", "   ", SetParamConstraint.None, gv, mv));
        Assert.Equal(50, pInt.Value);
        Assert.True(ParamUtils.SetParam("my_dbl", "   ", SetParamConstraint.None, gv, mv));
        Assert.Equal(2.5, pDbl.Value);

        // Non-numeric text on IntParam sets 0 (C++11 stringstream failbit behavior), -2147483648 leaves unchanged!
        Assert.True(ParamUtils.SetParam("my_int", "-2147483648", SetParamConstraint.None, gv, mv));
        Assert.Equal(50, pInt.Value);
        Assert.True(ParamUtils.SetParam("my_int", "not_a_number", SetParamConstraint.None, gv, mv));
        Assert.Equal(0, pInt.Value);
        Assert.True(ParamUtils.SetParam("my_int", "999999999999999", SetParamConstraint.None, gv, mv));
        Assert.Equal(int.MaxValue, pInt.Value);

        // BoolParam accepts 1/0, T/F, t/f, Y/y, N/n, "true"/"false" (first char); ignores unrecognized first char.
        Assert.True(ParamUtils.SetParam("my_bool", "false", SetParamConstraint.None, gv, mv));
        Assert.False(pBool.Value);
        Assert.True(ParamUtils.SetParam("my_bool", "true", SetParamConstraint.None, gv, mv));
        Assert.True(pBool.Value);
        Assert.True(ParamUtils.SetParam("my_bool", "0", SetParamConstraint.None, gv, mv));
        Assert.False(pBool.Value);
        Assert.True(ParamUtils.SetParam("my_bool", "1", SetParamConstraint.None, gv, mv));
        Assert.True(pBool.Value);
        Assert.True(ParamUtils.SetParam("my_bool", "F", SetParamConstraint.None, gv, mv));
        Assert.False(pBool.Value);
        Assert.True(ParamUtils.SetParam("my_bool", "T", SetParamConstraint.None, gv, mv));
        Assert.True(pBool.Value);
        Assert.True(ParamUtils.SetParam("my_bool", "invalid", SetParamConstraint.None, gv, mv));
        Assert.True(pBool.Value);

        // DoubleParam rejects "inf"/"nan" by setting 0.0; clamps overflow to +/-double.MaxValue.
        Assert.True(ParamUtils.SetParam("my_dbl", "inf", SetParamConstraint.None, gv, mv));
        Assert.Equal(0.0, pDbl.Value);
        Assert.True(ParamUtils.SetParam("my_dbl", "1e400", SetParamConstraint.None, gv, mv));
        Assert.Equal(double.MaxValue, pDbl.Value);
        Assert.True(ParamUtils.SetParam("my_dbl", "-1e400", SetParamConstraint.None, gv, mv));
        Assert.Equal(-double.MaxValue, pDbl.Value);

        // Constraints: NonInitOnly blocks init_only and ambigs_debug_z, allows my_int/debug_level_x/wordrec_display_y.
        Assert.True(ParamUtils.SetParam("init_only", "77", SetParamConstraint.NonInitOnly, gv, mv));
        Assert.Equal(5, pInit.Value);
        Assert.True(ParamUtils.SetParam("ambigs_debug_z", "77", SetParamConstraint.NonInitOnly, gv, mv));
        Assert.Equal(5, pInitDbg.Value);
        Assert.True(ParamUtils.SetParam("debug_level_x", "77", SetParamConstraint.NonInitOnly, gv, mv));
        Assert.Equal(77, pDbg.Value);

        // DebugOnly allows debug_level_x, wordrec_display_y, ambigs_debug_z; blocks my_int, init_only.
        Assert.True(ParamUtils.SetParam("my_int", "88", SetParamConstraint.DebugOnly, gv, mv));
        Assert.Equal(int.MaxValue, pInt.Value);
        Assert.True(ParamUtils.SetParam("wordrec_display_y", "88", SetParamConstraint.DebugOnly, gv, mv));
        Assert.Equal(88, pDisp.Value);
        Assert.True(ParamUtils.SetParam("ambigs_debug_z", "88", SetParamConstraint.DebugOnly, gv, mv));
        Assert.Equal(88, pInitDbg.Value);

        // NonDebugOnly allows my_int, init_only; blocks debug_level_x, wordrec_display_y, ambigs_debug_z.
        Assert.True(ParamUtils.SetParam("init_only", "99", SetParamConstraint.NonDebugOnly, gv, mv));
        Assert.Equal(99, pInit.Value);
        Assert.True(ParamUtils.SetParam("debug_level_x", "11", SetParamConstraint.NonDebugOnly, gv, mv));
        Assert.Equal(77, pDbg.Value);
    }

    // tessedit.cpp: ReadConfigFile resolution order (configs/, tessconfigs/, direct path) and TessLog warnings.
    [Fact]
    public void ReadConfigFileResolvesSearchPathsAndLogsWarnings()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), "tess-params-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(tempRoot, "configs"));
        Directory.CreateDirectory(Path.Combine(tempRoot, "tessconfigs"));
        var logs = new List<string>();
        Action<string>? prevSink = TessLog.Sink;
        TessLog.Sink = logs.Add;
        try
        {
            File.WriteAllText(Path.Combine(tempRoot, "configs", "both"), "tessedit_pageseg_mode 7\n");
            File.WriteAllText(Path.Combine(tempRoot, "tessconfigs", "both"), "tessedit_pageseg_mode 8\n");
            File.WriteAllText(Path.Combine(tempRoot, "tessconfigs", "only_tess"), "tessedit_pageseg_mode 9\r\n");
            string directPath = Path.Combine(tempRoot, "custom.cfg");
            File.WriteAllText(directPath, "# comment\ntessedit_char_whitelist ABC  \nunknown_xyz 1\n");

            var p = new LstmParams();
            p.MainSetup(tempRoot);

            // configs/ wins over tessconfigs/.
            Assert.False(p.ReadConfigFile("both", SetParamConstraint.None));
            Assert.True(p.GetIntVariable("tessedit_pageseg_mode", out int psm));
            Assert.Equal(7, psm);

            // tessconfigs/ is used when not in configs/.
            Assert.False(p.ReadConfigFile("only_tess", SetParamConstraint.None));
            Assert.True(p.GetIntVariable("tessedit_pageseg_mode", out psm));
            Assert.Equal(9, psm);

            // Direct file path works, preserves trailing spaces in StringParam, reports unknown param.
            logs.Clear();
            Assert.True(p.ReadConfigFile(directPath, SetParamConstraint.None));
            Assert.Equal("ABC  ", p.GetStringVariable("tessedit_char_whitelist"));
            Assert.Contains(logs, m => m.Contains("Warning: Parameter not found: unknown_xyz", StringComparison.Ordinal));

            // Missing file returns anyerr=true and logs read_params_file message.
            logs.Clear();
            Assert.True(p.ReadConfigFile("does_not_exist_anywhere", SetParamConstraint.None));
            Assert.Contains(logs, m => m.Contains("read_params_file: Can't open", StringComparison.Ordinal));
        }
        finally
        {
            TessLog.Sink = prevSink;
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    // tests/native/params/harness.cpp: Cross-OS kernel differential check (runs in `kernels` on Ubuntu/Windows/macOS).
    [Fact]
    public void NativeParamsAndScanUtilsDifferential()
    {
        string? path = Environment.GetEnvironmentVariable("TESS_PARAMS_EXPECTED");
        if (string.IsNullOrEmpty(path))
        {
            Assert.False(
                string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_PARAMS_EXPECTED is required in CI.");
            output.WriteLine("TESS_PARAMS_EXPECTED is not set; skipping native differential test.");
            return;
        }

        int gCount = 0;
        int setCount = 0;
        int fileCount = 0;
        int scanCount = 0;

        foreach (string line in File.ReadLines(path))
        {
            if (line.Length == 0)
            {
                continue;
            }

            string[] parts = line.Split('\t');
            switch (parts[0])
            {
                case "G":
                {
                    ulong bits = ulong.Parse(parts[1], CultureInfo.InvariantCulture);
                    double val = BitConverter.Int64BitsToDouble(unchecked((long)bits));
                    string actual = ParamUtils.FormatClassicDouble(val);
                    Assert.Equal(parts[2], actual);
                    gCount++;
                    break;
                }

                case "I":
                {
                    string input = FromHex(parts[1]);
                    bool expectedOk = parts[2] == "1";
                    int expectedVal = int.Parse(parts[3], CultureInfo.InvariantCulture);

                    var gv = new ParamsVectors();
                    var mv = new ParamsVectors();
                    var p = new IntParam(777, "p_int", "int param", false, mv);
                    bool ok = ParamUtils.SetParam("p_int", input, SetParamConstraint.None, gv, mv);
                    Assert.Equal(expectedOk, ok);
                    Assert.Equal(expectedVal, p.Value);
                    setCount++;
                    break;
                }

                case "B":
                {
                    bool initial = parts[1] == "1";
                    string input = FromHex(parts[2]);
                    bool expectedOk = parts[3] == "1";
                    bool expectedVal = parts[4] == "1";

                    var gv = new ParamsVectors();
                    var mv = new ParamsVectors();
                    var p = new BoolParam(initial, "p_bool", "bool param", false, mv);
                    bool ok = ParamUtils.SetParam("p_bool", input, SetParamConstraint.None, gv, mv);
                    Assert.Equal(expectedOk, ok);
                    Assert.Equal(expectedVal, p.Value);
                    setCount++;
                    break;
                }

                case "D":
                {
                    string input = FromHex(parts[1]);
                    bool expectedOk = parts[2] == "1";
                    ulong expectedBits = ulong.Parse(parts[3], CultureInfo.InvariantCulture);
                    string expectedStr = parts[4];

                    var gv = new ParamsVectors();
                    var mv = new ParamsVectors();
                    var p = new DoubleParam(-12.5, "p_dbl", "double param", false, mv);
                    bool ok = ParamUtils.SetParam("p_dbl", input, SetParamConstraint.None, gv, mv);
                    Assert.Equal(expectedOk, ok);
                    ulong actualBits = unchecked((ulong)BitConverter.DoubleToInt64Bits(p.Value));
                    Assert.Equal(expectedBits, actualBits);
                    Assert.True(ParamUtils.GetParamAsString("p_dbl", gv, mv, out string actualStr));
                    Assert.Equal(expectedStr, actualStr);
                    setCount++;
                    break;
                }

                case "S":
                {
                    string input = FromHex(parts[1]);
                    bool expectedOk = parts[2] == "1";
                    string expectedVal = FromHex(parts[3]);

                    var gv = new ParamsVectors();
                    var mv = new ParamsVectors();
                    var p = new StringParam("initial", "p_str", "string param", false, mv);
                    bool ok = ParamUtils.SetParam("p_str", input, SetParamConstraint.None, gv, mv);
                    Assert.Equal(expectedOk, ok);
                    Assert.Equal(expectedVal, p.CStr());
                    setCount++;
                    break;
                }

                case "C":
                {
                    var constraint = (SetParamConstraint)int.Parse(parts[1], CultureInfo.InvariantCulture);
                    string name = parts[2];
                    bool expectedOk = parts[3] == "1";
                    string expectedVal = parts[4];

                    var gv = new ParamsVectors();
                    var mv = new ParamsVectors();
                    _ = new IntParam(10, "plain_param", "d", false, mv);
                    _ = new IntParam(10, "init_param", "d", true, mv);
                    _ = new IntParam(10, "my_debug_param", "d", false, mv);
                    _ = new IntParam(10, "wordrec_display_x", "d", false, mv);
                    _ = new IntParam(10, "ambigs_debug_init", "d", true, mv);

                    bool ok = ParamUtils.SetParam(name, "99", constraint, gv, mv);
                    Assert.Equal(expectedOk, ok);
                    string actualVal = ParamUtils.GetParamAsString(name, gv, mv, out string s) ? s : "-";
                    Assert.Equal(expectedVal, actualVal);
                    setCount++;
                    break;
                }

                case "F":
                {
                    byte[] rawBytes = FromHexBytes(parts[1]);
                    bool expectedErr = parts[2] == "1";
                    int expectedInt = int.Parse(parts[3], CultureInfo.InvariantCulture);
                    bool expectedBool = parts[4] == "1";
                    string expectedStr = FromHex(parts[5]);
                    ulong expectedDblBits = ulong.Parse(parts[6], CultureInfo.InvariantCulture);

                    var gv = new ParamsVectors();
                    var mv = new ParamsVectors();
                    var pInt = new IntParam(7, "p_int", "i", false, mv);
                    var pBool = new BoolParam(false, "p_bool", "b", false, mv);
                    var pStr = new StringParam("init", "p_str", "s", false, mv);
                    var pDbl = new DoubleParam(1.5, "p_dbl", "d", false, mv);

                    var fp = new TFile();
                    Assert.True(fp.Open(rawBytes));
                    bool anyerr = ParamUtils.ReadParamsFromFp(SetParamConstraint.None, fp, gv, mv);
                    Assert.Equal(expectedErr, anyerr);
                    Assert.Equal(expectedInt, pInt.Value);
                    Assert.Equal(expectedBool, pBool.Value);
                    Assert.Equal(expectedStr, pStr.CStr());
                    Assert.Equal(expectedDblBits, unchecked((ulong)BitConverter.DoubleToInt64Bits(pDbl.Value)));
                    fileCount++;
                    break;
                }

                case "U":
                {
                    ReplayScanUtilsCase(parts);
                    scanCount++;
                    break;
                }
            }
        }

        Assert.True(gCount > 4500);
        Assert.True(setCount > 150);
        Assert.Equal(9, fileCount);
        Assert.Equal(8, scanCount);
        output.WriteLine($"Verified {gCount} double formats, {setCount} SetParam cases, {fileCount} config files, {scanCount} tfscanf cases.");
    }

    // Oracle byte-for-byte differential check against `tessdump params` across:
    // - All 6 corpus languages (eng, deu, rus, ara, hin, chi_sim)
    // - All 27 upstream configs in share/tessdata/configs
    // - All 6 upstream tessconfigs in share/tessdata/tessconfigs
    // - Multi-config + `-c` override combination on hin.
    [Fact]
    public void OracleTessdumpParamsMatchesByteForByte()
    {
        string? corpus = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        string? refDir = Environment.GetEnvironmentVariable("TESS_PARAMS_ORACLE_REFERENCE");
        if (string.IsNullOrWhiteSpace(corpus) || string.IsNullOrWhiteSpace(refDir))
        {
            Assert.False(
                string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase),
                "TESS_CORPUS_DIR and TESS_PARAMS_ORACLE_REFERENCE are required in CI.");
            output.WriteLine("TESS_CORPUS_DIR or TESS_PARAMS_ORACLE_REFERENCE not set; skipping oracle dump check.");
            return;
        }

        // Copy tessdata_fast models + upstream configs/ and tessconfigs/ into a staging tessdata root
        // so ReadConfigFile resolves bare config names through <datadir>/configs/<name> and
        // <datadir>/tessconfigs/<name> identically to Tesseract.
        string stageDir = Path.Combine(Path.GetTempPath(), "tess-oracle-stage-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(stageDir, "configs"));
        Directory.CreateDirectory(Path.Combine(stageDir, "tessconfigs"));
        try
        {
            string fastDir = Path.Combine(corpus, "models", "tessdata_fast");
            foreach (string modelFile in Directory.GetFiles(fastDir, "*.traineddata"))
            {
                File.Copy(modelFile, Path.Combine(stageDir, Path.GetFileName(modelFile)));
            }

            foreach (string cfgFile in Directory.GetFiles(Path.Combine(refDir, "data", "configs")))
            {
                File.Copy(cfgFile, Path.Combine(stageDir, "configs", Path.GetFileName(cfgFile)));
            }

            foreach (string cfgFile in Directory.GetFiles(Path.Combine(refDir, "data", "tessconfigs")))
            {
                File.Copy(cfgFile, Path.Combine(stageDir, "tessconfigs", Path.GetFileName(cfgFile)));
            }

            // 1. Check all 6 languages with default config (includes embedded lang.config in hin and chi_sim).
            string[] langs = { "eng", "deu", "rus", "ara", "hin", "chi_sim" };
            foreach (string lang in langs)
            {
                byte[] expected = File.ReadAllBytes(Path.Combine(refDir, "langs", lang + ".txt"));
                var p = new LstmParams();
                Assert.True(p.InitLangConfig(stageDir, lang), $"InitLangConfig failed for {lang}");
                byte[] actual = Encoding.UTF8.GetBytes(p.DumpParams());
                AssertBytesEqual(expected, actual, $"lang={lang}");
            }

            // 2. Check all 27 upstream configs resolved by bare name under <datadir>/configs/.
            string[] configExpectedFiles = Directory.GetFiles(Path.Combine(refDir, "configs"), "*.txt");
            Array.Sort(configExpectedFiles, StringComparer.Ordinal);
            Assert.Equal(27, configExpectedFiles.Length);
            int changedConfigs = 0;
            byte[] engDefault = File.ReadAllBytes(Path.Combine(refDir, "langs", "eng.txt"));

            foreach (string expectedPath in configExpectedFiles)
            {
                string configName = Path.GetFileNameWithoutExtension(expectedPath);
                byte[] expected = File.ReadAllBytes(expectedPath);
                var p = new LstmParams();
                Assert.True(
                    p.InitLangConfig(stageDir, "eng", new[] { configName }),
                    $"InitLangConfig failed for config {configName}");
                byte[] actual = Encoding.UTF8.GetBytes(p.DumpParams());
                AssertBytesEqual(expected, actual, $"config={configName}");
                if (!actual.AsSpan().SequenceEqual(engDefault))
                {
                    changedConfigs++;
                }
            }

            Assert.True(changedConfigs >= 20, $"Expected >= 20 configs to change parameters, got {changedConfigs}.");

            // 3. Check all 6 upstream tessconfigs resolved by bare name under <datadir>/tessconfigs/.
            string[] tessconfigExpectedFiles = Directory.GetFiles(Path.Combine(refDir, "tessconfigs"), "*.txt");
            Array.Sort(tessconfigExpectedFiles, StringComparer.Ordinal);
            Assert.Equal(6, tessconfigExpectedFiles.Length);

            foreach (string expectedPath in tessconfigExpectedFiles)
            {
                string configName = Path.GetFileNameWithoutExtension(expectedPath);
                byte[] expected = File.ReadAllBytes(expectedPath);
                var p = new LstmParams();
                Assert.True(
                    p.InitLangConfig(stageDir, "eng", new[] { configName }),
                    $"InitLangConfig failed for tessconfig {configName}");
                byte[] actual = Encoding.UTF8.GetBytes(p.DumpParams());
                AssertBytesEqual(expected, actual, $"tessconfig={configName}");
            }

            // 4. Check combined language + multiple configs + `-c` variable overrides.
            byte[] comboExpected = File.ReadAllBytes(Path.Combine(refDir, "combo", "hin-tsv-digits-vars.txt"));
            var comboParams = new LstmParams();
            Assert.True(comboParams.InitLangConfig(
                stageDir,
                "hin",
                new[] { "tsv", "digits" },
                new[] { "tessedit_char_blacklist", "textord_noise_hfract" },
                new[] { "xyz", "0.125" }));
            byte[] comboActual = Encoding.UTF8.GetBytes(comboParams.DumpParams());
            AssertBytesEqual(comboExpected, comboActual, "combo=hin+tsv+digits+vars");

            output.WriteLine(
                $"Verified byte-for-byte parity on {langs.Length} languages, " +
                $"{configExpectedFiles.Length} configs ({changedConfigs} non-default), " +
                $"{tessconfigExpectedFiles.Length} tessconfigs, and multi-config + -c override.");
        }
        finally
        {
            if (Directory.Exists(stageDir))
            {
                Directory.Delete(stageDir, recursive: true);
            }
        }
    }

    private static void ReplayScanUtilsCase(string[] parts)
    {
        int caseId = int.Parse(parts[1], CultureInfo.InvariantCulture);
        switch (caseId)
        {
            case 1:
            {
                var x1 = ScanArg.Int32();
                var y1 = ScanArg.Int32();
                var x2 = ScanArg.Int32();
                var y2 = ScanArg.Int32();
                int rv = ScanUtils.Tfscanf("  12 34 567 890 TextZone\n", "%d %d %d %d %*s", x1, y1, x2, y2);
                Assert.Equal(int.Parse(parts[2], CultureInfo.InvariantCulture), rv);
                Assert.Equal(int.Parse(parts[3], CultureInfo.InvariantCulture), x1.Value);
                Assert.Equal(int.Parse(parts[4], CultureInfo.InvariantCulture), y1.Value);
                Assert.Equal(int.Parse(parts[5], CultureInfo.InvariantCulture), x2.Value);
                Assert.Equal(int.Parse(parts[6], CultureInfo.InvariantCulture), y2.Value);
                break;
            }
            case 2:
            {
                var a = ScanArg.Int32();
                var b = ScanArg.Int32();
                var c = ScanArg.Int32();
                var d = ScanArg.Int32();
                var o = ScanArg.UInt32();
                var x = ScanArg.UInt32();
                var u = ScanArg.UInt32();
                var n = ScanArg.Int32();
                int rv = ScanUtils.Tfscanf(
                    "42 052 0x2a -0X2A 77 deadBEEF 4294967295",
                    "%i %i %i %i %o %x %u%n",
                    a, b, c, d, o, x, u, n);
                Assert.Equal(int.Parse(parts[2], CultureInfo.InvariantCulture), rv);
                Assert.Equal(int.Parse(parts[3], CultureInfo.InvariantCulture), a.Value);
                Assert.Equal(int.Parse(parts[4], CultureInfo.InvariantCulture), b.Value);
                Assert.Equal(int.Parse(parts[5], CultureInfo.InvariantCulture), c.Value);
                Assert.Equal(int.Parse(parts[6], CultureInfo.InvariantCulture), d.Value);
                Assert.Equal(uint.Parse(parts[7], CultureInfo.InvariantCulture), o.Value);
                Assert.Equal(uint.Parse(parts[8], CultureInfo.InvariantCulture), x.Value);
                Assert.Equal(uint.Parse(parts[9], CultureInfo.InvariantCulture), u.Value);
                Assert.Equal(int.Parse(parts[10], CultureInfo.InvariantCulture), n.Value);
                break;
            }
            case 3:
            {
                var f1 = ScanArg.Single();
                var f2 = ScanArg.Single();
                var f3 = ScanArg.Single();
                var d1 = ScanArg.Double();
                var d2 = ScanArg.Double();
                var d3 = ScanArg.Double();
                int rv = ScanUtils.Tfscanf(
                    "42.5 -0.001 6.25e-2 1e23 1e210 -1e+4",
                    "%f %e %g %lf %lg %le",
                    f1, f2, f3, d1, d2, d3);
                Assert.Equal(int.Parse(parts[2], CultureInfo.InvariantCulture), rv);
                Assert.Equal(uint.Parse(parts[3], CultureInfo.InvariantCulture), unchecked((uint)BitConverter.SingleToInt32Bits(f1.Value)));
                Assert.Equal(uint.Parse(parts[4], CultureInfo.InvariantCulture), unchecked((uint)BitConverter.SingleToInt32Bits(f2.Value)));
                Assert.Equal(uint.Parse(parts[5], CultureInfo.InvariantCulture), unchecked((uint)BitConverter.SingleToInt32Bits(f3.Value)));
                Assert.Equal(ulong.Parse(parts[6], CultureInfo.InvariantCulture), unchecked((ulong)BitConverter.DoubleToInt64Bits(d1.Value)));
                Assert.Equal(ulong.Parse(parts[7], CultureInfo.InvariantCulture), unchecked((ulong)BitConverter.DoubleToInt64Bits(d2.Value)));
                Assert.Equal(ulong.Parse(parts[8], CultureInfo.InvariantCulture), unchecked((ulong)BitConverter.DoubleToInt64Bits(d3.Value)));
                break;
            }
            case 4:
            {
                var cbuf = ScanArg.String();
                var s1 = ScanArg.String();
                var s2 = ScanArg.String();
                var pct = ScanArg.Int32();
                int rv = ScanUtils.Tfscanf("   XYZhello_world 100% done", "%3c%5s%15s %d%% %15s", cbuf, s1, s2, pct, s2);
                Assert.Equal(int.Parse(parts[2], CultureInfo.InvariantCulture), rv);
                Assert.Equal(FromHex(parts[3]), cbuf.Value);
                Assert.Equal(FromHex(parts[4]), s1.Value);
                Assert.Equal(int.Parse(parts[5], CultureInfo.InvariantCulture), pct.Value);
                Assert.Equal(FromHex(parts[6]), s2.Value);
                break;
            }
            case 5:
            {
                var fp1 = new ScanInput("banana123_stop");
                var m1 = ScanArg.String();
                int rv1 = ScanUtils.Tfscanf(fp1, "%[abn]", m1);
                var m2 = ScanArg.String();
                int rv2 = ScanUtils.Tfscanf(fp1, "%[^_]", m2);

                var fp2 = new ScanInput("banana123_stop");
                var m3 = ScanArg.String();
                var m4 = ScanArg.String();
                int rv3 = ScanUtils.Tfscanf(fp2, "%[abn]%[^_]", m3, m4);

                Assert.Equal(int.Parse(parts[2], CultureInfo.InvariantCulture), rv1);
                Assert.Equal(FromHex(parts[3]), m1.Value);
                Assert.Equal(int.Parse(parts[4], CultureInfo.InvariantCulture), rv2);
                Assert.Equal(FromHex(parts[5]), m2.Value);
                Assert.Equal(int.Parse(parts[6], CultureInfo.InvariantCulture), rv3);
                Assert.Equal(FromHex(parts[7]), m3.Value);
                Assert.Equal(FromHex(parts[8]), m4.Value);
                break;
            }
            case 6:
            {
                var m1 = ScanArg.String();
                int rv = ScanUtils.Tfscanf("0123abc", "%[a-d]", m1);
                Assert.Equal(int.Parse(parts[2], CultureInfo.InvariantCulture), rv);
                Assert.Equal(FromHex(parts[3]), m1.Value);
                break;
            }
            case 7:
            {
                var x = ScanArg.Int32(99);
                int rv1 = ScanUtils.Tfscanf("   \t\n  ", "%d", x);
                var y = ScanArg.Int32(99);
                var z = ScanArg.Int32(99);
                int rv2 = ScanUtils.Tfscanf("55   ", "%d %d", y, z);

                Assert.Equal(int.Parse(parts[2], CultureInfo.InvariantCulture), rv1);
                Assert.Equal(int.Parse(parts[3], CultureInfo.InvariantCulture), x.Value);
                Assert.Equal(int.Parse(parts[4], CultureInfo.InvariantCulture), rv2);
                Assert.Equal(int.Parse(parts[5], CultureInfo.InvariantCulture), y.Value);
                Assert.Equal(int.Parse(parts[6], CultureInfo.InvariantCulture), z.Value);
                break;
            }
            case 8:
            {
                var b = ScanArg.Byte();
                var h = ScanArg.Int16();
                var ll = ScanArg.Int64();
                int rv = ScanUtils.Tfscanf("300 70000 -9000000000000000000", "%hhu %hd %lld", b, h, ll);
                Assert.Equal(int.Parse(parts[2], CultureInfo.InvariantCulture), rv);
                Assert.Equal((byte)int.Parse(parts[3], CultureInfo.InvariantCulture), b.Value);
                Assert.Equal((short)int.Parse(parts[4], CultureInfo.InvariantCulture), h.Value);
                Assert.Equal(long.Parse(parts[5], CultureInfo.InvariantCulture), ll.Value);
                break;
            }
        }
    }

    private static byte[] FromHexBytes(string hex)
    {
        if (hex == "-")
        {
            return Array.Empty<byte>();
        }

        return Convert.FromHexString(hex);
    }

    private static string FromHex(string hex)
    {
        if (hex == "-")
        {
            return string.Empty;
        }

        return Encoding.UTF8.GetString(Convert.FromHexString(hex));
    }

    private static void AssertBytesEqual(byte[] expected, byte[] actual, string context)
    {
        if (expected.AsSpan().SequenceEqual(actual))
        {
            return;
        }

        string[] expLines = Encoding.UTF8.GetString(expected).Split('\n');
        string[] actLines = Encoding.UTF8.GetString(actual).Split('\n');
        int min = Math.Min(expLines.Length, actLines.Length);
        for (int i = 0; i < min; i++)
        {
            if (!string.Equals(expLines[i], actLines[i], StringComparison.Ordinal))
            {
                Assert.Fail(
                    $"{context}: mismatch at line {i + 1}:\n" +
                    $"  expected: {expLines[i]}\n" +
                    $"  actual:   {actLines[i]}");
            }
        }

        Assert.Fail($"{context}: byte length mismatch (expected {expected.Length}, actual {actual.Length}).");
    }
}
