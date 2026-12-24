using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Options;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// The scripts and styles of the CrestApps.Core npm packages are served from the CDN with a hash the browser checks
/// (<c>SetCdnIntegrity</c>). The hashes are written by hand. A wrong one makes the browser block the file when the site
/// uses the CDN, so the chat or the page tools stop working, and nothing else shows it.
/// </summary>
/// <remarks>
/// The asset build copies the package's files into each module unchanged, so each hash must match the module's own
/// copy. The modules also pin the package version twice: in package.json, which the copies come from, and in
/// <see cref="AIChatUiCdn"/> or <see cref="WebMcpCdn"/>, which the CDN URLs use.
/// </remarks>
public sealed class CrestAppsPackageIntegrityTests
{
    private static readonly string[] _distUrls = [AIChatUiCdn.DistUrl, WebMcpCdn.DistUrl];

    // The modules whose resource manifests serve files of the CrestApps.Core packages.
    private static readonly Assembly[] _modules =
    [
        typeof(global::CrestApps.OrchardCore.AI.Startup).Assembly,
        typeof(global::CrestApps.OrchardCore.AI.Chat.Interactions.Startup).Assembly,
        typeof(global::CrestApps.OrchardCore.AI.WebMcp.Startup).Assembly,
        typeof(global::CrestApps.OrchardCore.Resources.Startup).Assembly,
    ];

    /// <summary>
    /// Each file of a CrestApps.Core package that a resource manifest serves from the CDN, with the hash it declares.
    /// </summary>
    public static TheoryData<string, string, string> PackageFiles()
    {
        var data = new TheoryData<string, string, string>();

        foreach (var (localUrl, cdnUrl, integrity) in ReadPackageFiles())
        {
            data.Add(cdnUrl, localUrl, integrity);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(PackageFiles))]
    public void TheHashOfACdnFile_MatchesTheModulesCopy(string cdnUrl, string localUrl, string integrity)
    {
        // Arrange
        var file = LocalPath(localUrl);
        var separator = integrity.IndexOf('-', StringComparison.Ordinal);

        Assert.True(File.Exists(file), $"'{localUrl}' is served locally, but '{file}' does not exist.");
        Assert.True(separator > 0, $"'{integrity}' is not a hash such as sha384-....");

        // Act
        var hash = Hash(integrity[..separator], File.ReadAllBytes(file));

        // Assert
        Assert.True(
            hash == integrity[(separator + 1)..],
            $"The hash given for {cdnUrl} does not match {localUrl}. When the package version changes, update the hashes: {integrity[..separator]}-{hash}");
    }

    [Fact]
    public void EveryCrestAppsPackageFile_HasAHash()
    {
        // Act
        var files = ReadPackageFiles().ToList();

        // Assert: both packages are found, and nothing served from them goes without a hash.
        Assert.Contains(files, file => file.CdnUrl.StartsWith(AIChatUiCdn.DistUrl, StringComparison.Ordinal));
        Assert.Contains(files, file => file.CdnUrl.StartsWith(WebMcpCdn.DistUrl, StringComparison.Ordinal));
        Assert.DoesNotContain(files, file => string.IsNullOrEmpty(file.Integrity));
    }

    [Theory]
    [InlineData("CrestApps.OrchardCore.AI.Chat", "@crestapps/ai-chat-ui")]
    [InlineData("CrestApps.OrchardCore.AI.Chat.Interactions", "@crestapps/ai-chat-ui")]
    [InlineData("CrestApps.OrchardCore.Resources", "@crestapps/ai-chat-ui")]
    [InlineData("CrestApps.OrchardCore.AI.WebMcp", "@crestapps/webmcp")]
    public void ThePackageVersion_IsTheOneTheCdnUrlsUse(string module, string package)
    {
        // Arrange
        var packageJson = Path.Combine(FindRepositoryRoot(), "src", "Modules", module, "package.json");
        var expected = package == "@crestapps/webmcp" ? WebMcpCdn.Version : AIChatUiCdn.Version;

        // Act
        using var document = JsonDocument.Parse(File.ReadAllText(packageJson));
        var version = document.RootElement.GetProperty("dependencies").GetProperty(package).GetString();

        // Assert
        Assert.Equal(expected, version);
    }

    private static IEnumerable<(string LocalUrl, string CdnUrl, string Integrity)> ReadPackageFiles()
    {
        var options = new ResourceManagementOptions();

        foreach (var configuration in _modules.SelectMany(module => module.GetTypes())
            .Where(type => !type.IsAbstract && typeof(IConfigureOptions<ResourceManagementOptions>).IsAssignableFrom(type)))
        {
            ((IConfigureOptions<ResourceManagementOptions>)Activator.CreateInstance(configuration, nonPublic: true)).Configure(options);
        }

        foreach (var definition in options.ResourceManifests
            .SelectMany(manifest => new[] { "script", "stylesheet" }.SelectMany(type => manifest.GetResources(type).Values))
            .SelectMany(definitions => definitions))
        {
            foreach (var file in new[]
            {
                (definition.Url, definition.UrlCdn, definition.CdnIntegrity),
                (definition.UrlDebug, definition.UrlCdnDebug, definition.CdnDebugIntegrity),
            })
            {
                if (file.Item2 is not null && _distUrls.Any(url => file.Item2.StartsWith(url, StringComparison.Ordinal)))
                {
                    yield return file;
                }
            }
        }
    }

    // ~/CrestApps.OrchardCore.Resources/scripts/x.js is src/Modules/CrestApps.OrchardCore.Resources/wwwroot/scripts/x.js.
    private static string LocalPath(string localUrl)
    {
        var path = localUrl.TrimStart('~', '/').Split('/');

        return Path.Combine([FindRepositoryRoot(), "src", "Modules", path[0], "wwwroot", .. path[1..]]);
    }

    private static string Hash(string algorithm, byte[] content)
    {
        var hash = algorithm switch
        {
            "sha256" => SHA256.HashData(content),
            "sha384" => SHA384.HashData(content),
            "sha512" => SHA512.HashData(content),
            _ => throw new NotSupportedException($"'{algorithm}' is not a hash a browser checks."),
        };

        return Convert.ToBase64String(hash);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);

        while (directory is not null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "src"))
                && Directory.Exists(Path.Combine(directory.FullName, "tests", "CrestApps.OrchardCore.Tests")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Unable to locate the repository root from the test assembly location.");
    }
}
