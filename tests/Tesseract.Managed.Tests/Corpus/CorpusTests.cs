using System;
using System.Globalization;
using System.IO;
using Xunit.Abstractions;

namespace Tesseract.Tests.Corpus;

public sealed class CorpusTests
{
    private readonly ITestOutputHelper output;

    public CorpusTests(ITestOutputHelper output) => this.output = output;

    [Fact]
    public void ManifestFilesExistAndHaveExpectedSizes()
    {
        string? corpusDirectory = Environment.GetEnvironmentVariable("TESS_CORPUS_DIR");
        if (string.IsNullOrWhiteSpace(corpusDirectory))
        {
            if (string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase))
                Assert.Fail("TESS_CORPUS_DIR is required in CI.");

            output.WriteLine("TESS_CORPUS_DIR is not set; corpus checks are skipped locally.");
            return;
        }

        string root = Path.GetFullPath(corpusDirectory);
        string manifestPath = Path.Combine(AppContext.BaseDirectory, "corpus", "manifest.tsv");
        Assert.True(File.Exists(manifestPath), $"Corpus manifest not found: {manifestPath}");

        string[] lines = File.ReadAllLines(manifestPath);
        Assert.True(lines.Length > 1, "Corpus manifest has no file entries.");
        Assert.Equal("path\turl\tsha256\tsize\tlicense\tset", lines[0]);

        int checkedFiles = 0;
        for (int lineNumber = 1; lineNumber < lines.Length; lineNumber++)
        {
            string line = lines[lineNumber];
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("#", StringComparison.Ordinal))
                continue;

            string[] fields = line.Split('\t');
            Assert.Equal(6, fields.Length);

            string relativePath = fields[0];
            Assert.False(Path.IsPathRooted(relativePath), $"Corpus path must be relative: {relativePath}");
            string[] segments = relativePath.Split('/');
            Assert.DoesNotContain("..", segments);

            long expectedSize = long.Parse(fields[3], CultureInfo.InvariantCulture);
            string fullPath = Path.GetFullPath(Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
            string pathFromRoot = Path.GetRelativePath(root, fullPath);
            Assert.False(
                pathFromRoot == ".." || pathFromRoot.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal),
                $"Corpus path escapes the corpus directory: {relativePath}");
            Assert.True(File.Exists(fullPath), $"Missing corpus file: {relativePath}");

            long actualSize = new FileInfo(fullPath).Length;
            Assert.Equal(expectedSize, actualSize);
            checkedFiles++;
        }

        Assert.True(checkedFiles > 0, "No corpus files were checked.");
        output.WriteLine($"Verified {checkedFiles} corpus files under {root}.");
    }
}
