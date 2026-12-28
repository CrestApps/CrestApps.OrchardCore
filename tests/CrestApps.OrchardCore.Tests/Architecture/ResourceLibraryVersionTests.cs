using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// The Resources module serves libraries such as Chart.js from its own copy, or from the CDN when the site uses it. The
/// CDN address, the version and the hash the browser checks are written by hand, so an updated npm package leaves them
/// behind: the site then runs another version from the CDN than from its own copy. A wrong hash makes the browser
/// block the file, and nothing else shows it.
/// </summary>
/// <remarks>
/// The files of the CrestApps.Core packages are checked by <see cref="CrestAppsPackageIntegrityTests"/>.
/// </remarks>
public sealed partial class ResourceLibraryVersionTests
{
    // Libraries without a CDN address, so only their version can be compared.
    private static readonly Dictionary<string, string> _packagesOfLocalResources = new(StringComparer.Ordinal)
    {
        ["d3"] = "d3",
        ["d3-flextree"] = "d3-flextree",
        ["d3-org-chart"] = "d3-org-chart",
        ["easymde"] = "easymde",
        ["sip.js"] = "sip.js",
        ["telnyx-webrtc"] = "@telnyx/webrtc",
    };

    // highlight.js comes from the CDN only, and the asset build makes the module's own copy of marked, so there is no copy
    // of the CDN's file to compare with.
    private static readonly string[] _scriptsWithoutCopy = ["highlightjs", "marked"];

    // These mix LF and CRLF on the CDN, and Git stores the copies with LF, so the hash can't be made from the copy.
    private static readonly string[] _filesWithMixedLineEndings = ["/dist/leaflet-src.js", "/dist/flatpickr.js"];

    [Fact]
    public void EveryLibrary_HasTheVersionOfItsPackage()
    {
        // Arrange
        using var packageLock = JsonDocument.Parse(File.ReadAllText(Path.Combine(ProjectReferenceRulesTests.FindRepositoryRoot(), "package-lock.json")));
        var packages = packageLock.RootElement.GetProperty("packages");
        var failures = new List<string>();
        var compared = 0;

        // Act
        foreach (var (type, name, definition) in ReadDefinitions())
        {
            var cdnFiles = new[] { definition.UrlCdn, definition.UrlCdnDebug }
                .Where(url => url is not null)
                .Select(url => (Url: url, Match: CdnUrlRegex().Match(url)))
                .Where(file => file.Match.Success)
                .ToArray();
            var package = cdnFiles.Length > 0
                ? cdnFiles[0].Match.Groups["package"].Value
                : _packagesOfLocalResources.GetValueOrDefault(name);

            if (package is null)
            {
                continue;
            }

            compared++;

            var expected = packages.GetProperty($"node_modules/{package}").GetProperty("version").GetString();

            if (definition.Version != expected)
            {
                failures.Add($"The {type} '{name}' has version {definition.Version}, but {package} is {expected}.");
            }

            failures.AddRange(cdnFiles
                .Where(file => file.Match.Groups["version"].Value != expected)
                .Select(file => $"The {type} '{name}' uses {file.Url}, but {package} is {expected}."));
        }

        // Assert
        // Guards the scan itself.
        Assert.True(compared > 20, $"Only {compared} libraries were compared.");
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public void EveryHash_MatchesTheModulesCopy()
    {
        // Arrange
        var failures = new List<string>();
        var compared = 0;

        // Act
        foreach (var (type, name, definition) in ReadDefinitions())
        {
            if (type == "script" && _scriptsWithoutCopy.Contains(name))
            {
                continue;
            }

            // FullCalendar has no minified file on the CDN, so its hash is the one of the readable copy.
            var hashes = new[] { definition.Url, definition.UrlDebug }
                .Where(url => url is not null)
                .SelectMany(url => ReadWithEitherLineEnding(LocalPath(url)))
                .Select(content => $"sha384-{Convert.ToBase64String(SHA384.HashData(content))}")
                .Distinct()
                .ToArray();

            foreach (var (url, integrity) in new[]
            {
                (definition.UrlCdn, definition.CdnIntegrity),
                (definition.UrlCdnDebug, definition.CdnDebugIntegrity),
            })
            {
                if (url is null || !CdnUrlRegex().IsMatch(url) || _filesWithMixedLineEndings.Any(file => url.EndsWith(file, StringComparison.Ordinal)))
                {
                    continue;
                }

                compared++;

                if (!hashes.Contains(integrity))
                {
                    failures.Add($"The hash of {url} doesn't match the module's copy: {string.Join(" or ", hashes)}.");
                }
            }
        }

        // Assert
        // Guards the scan itself.
        Assert.True(compared > 20, $"Only {compared} hashes were compared.");
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static IEnumerable<(string Type, string Name, ResourceDefinition Definition)> ReadDefinitions()
    {
        var options = new ResourceManagementOptions();

        foreach (var configuration in typeof(global::CrestApps.OrchardCore.Resources.Startup).Assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(IConfigureOptions<ResourceManagementOptions>).IsAssignableFrom(type)))
        {
            ((IConfigureOptions<ResourceManagementOptions>)Activator.CreateInstance(configuration, nonPublic: true)).Configure(options);
        }

        return
            from manifest in options.ResourceManifests
            from type in new[] { "script", "stylesheet" }
            from resource in manifest.GetResources(type)
            from definition in resource.Value
            select (type, resource.Key, definition);
    }

    // Git stores the copies with LF, and a few files on the CDN have CRLF, such as leaflet.css.
    private static IEnumerable<byte[]> ReadWithEitherLineEnding(string path)
    {
        var content = File.ReadAllBytes(path);

        yield return content;

        // Latin-1 keeps every byte as it is.
        yield return Encoding.Latin1.GetBytes(Encoding.Latin1.GetString(content).ReplaceLineEndings("\n").Replace("\n", "\r\n", StringComparison.Ordinal));
    }

    // ~/CrestApps.OrchardCore.Resources/scripts/x.js is src/Modules/CrestApps.OrchardCore.Resources/wwwroot/scripts/x.js.
    private static string LocalPath(string localUrl)
    {
        var path = localUrl.TrimStart('~', '/').Split('/');

        return Path.Combine([ProjectReferenceRulesTests.FindRepositoryRoot(), "src", "Modules", path[0], "wwwroot", .. path[1..]]);
    }

    // The packages of CrestApps.Core have a version of their own in the address.
    [GeneratedRegex(@"^https://(?:cdn\.jsdelivr\.net/npm/(?!@crestapps/)(?<package>(?:@[^/]+/)?[^@/]+)@|cdnjs\.cloudflare\.com/ajax/libs/(?<package>[^/]+)/)(?<version>[^/]+)/")]
    private static partial Regex CdnUrlRegex();
}
