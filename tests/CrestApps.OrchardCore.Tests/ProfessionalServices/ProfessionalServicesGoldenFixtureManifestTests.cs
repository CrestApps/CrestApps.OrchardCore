using System.Security.Cryptography;
using System.Text;

namespace CrestApps.OrchardCore.Tests.ProfessionalServices;

/// <summary>
/// Guards the professional services golden fixtures in <c>tests/fixtures/psa</c> (plan decision D-18): every fixture file must be listed in
/// <c>MANIFEST.sha256</c> with its current SHA-256, and every listed file must exist. A change to expected values is then
/// always a visible edit of two files that a maintainer reviews, never a silent edit by the implementation.
/// </summary>
public sealed class ProfessionalServicesGoldenFixtureManifestTests
{
    private const string ManifestFileName = "MANIFEST.sha256";

    [Fact]
    public void Manifest_EveryFixtureFile_IsListedWithItsCurrentHash()
    {
        // Arrange
        var root = FindFixtureRoot();
        var manifest = ReadManifest(root);
        var files = ListFixtureFiles(root);

        // Act
        var problems = new List<string>();

        foreach (var file in files)
        {
            if (!manifest.TryGetValue(file, out var expectedHash))
            {
                problems.Add($"{file}: not listed in {ManifestFileName}.");
                continue;
            }

            var actualHash = ComputeHash(Path.Combine(root, file));

            if (!string.Equals(expectedHash, actualHash, StringComparison.Ordinal))
            {
                problems.Add($"{file}: hash {actualHash} differs from the manifest ({expectedHash}).");
            }
        }

        foreach (var listed in manifest.Keys.Except(files, StringComparer.Ordinal))
        {
            problems.Add($"{listed}: listed in {ManifestFileName} but the file does not exist.");
        }

        // Assert
        Assert.True(problems.Count == 0, "Golden fixtures changed without a manifest change:" + Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    [Fact]
    public void Hash_IgnoresLineEndingStyle()
    {
        // Arrange
        var lf = Encoding.UTF8.GetBytes("{\n  \"a\": 1\n}\n");
        var crlf = Encoding.UTF8.GetBytes("{\r\n  \"a\": 1\r\n}\r\n");

        // Act
        var lfHash = ComputeHash(lf);
        var crlfHash = ComputeHash(crlf);

        // Assert
        Assert.Equal(lfHash, crlfHash);
    }

    /// <summary>
    /// Computes the manifest hash of a fixture file: SHA-256 of its bytes with CRLF line endings normalized to LF, so a
    /// Windows checkout and a Linux checkout hash the same.
    /// </summary>
    /// <param name="path">The full path of the fixture file.</param>
    /// <returns>The lower-case hexadecimal hash.</returns>
    internal static string ComputeHash(string path)
        => ComputeHash(File.ReadAllBytes(path));

    private static string ComputeHash(byte[] bytes)
    {
        var normalized = new List<byte>(bytes.Length);

        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == (byte)'\r' && i + 1 < bytes.Length && bytes[i + 1] == (byte)'\n')
            {
                continue;
            }

            normalized.Add(bytes[i]);
        }

        return Convert.ToHexStringLower(SHA256.HashData(normalized.ToArray()));
    }

    private static Dictionary<string, string> ReadManifest(string root)
    {
        var path = Path.Combine(root, ManifestFileName);
        var manifest = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var line in File.ReadAllLines(path))
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
            {
                continue;
            }

            var separator = line.IndexOf("  ", StringComparison.Ordinal);

            Assert.True(separator > 0, $"Malformed manifest line '{line}': expected '<sha256>  <relative path>'.");

            manifest[line[(separator + 2)..].Trim()] = line[..separator].Trim().ToLowerInvariant();
        }

        return manifest;
    }

    private static List<string> ListFixtureFiles(string root)
        => Directory.EnumerateFiles(root, "*.json", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .OrderBy(path => path, StringComparer.Ordinal)
            .ToList();

    private static string FindFixtureRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, "tests", "fixtures", "psa");

            if (File.Exists(Path.Combine(candidate, ManifestFileName)))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException($"tests/fixtures/psa/{ManifestFileName} was not found above the test output folder.");
    }
}
