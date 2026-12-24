using System.Net;
using CrestApps.OrchardCore.AI.Agent.Media;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.FileStorage;
using OrchardCore.Infrastructure;
using OrchardCore.Media;

namespace CrestApps.OrchardCore.Tests.Agent.Media;

/// <summary>
/// The tool that puts a new file from a public address in the media library. It follows the upload of the Media
/// Library (extension rule, size limit, file creation pipeline, no overwrite unless asked), checks no permission, and
/// it never fetches an address on the site's own network.
/// </summary>
public sealed class MediaFileCreationToolsTests
{
    [Fact]
    public async Task ImportMediaFromUrl_StoresTheFileUnderTheNameOfTheAddress()
    {
        // Arrange
        var harness = new MediaToolHarness();

        harness.Store.AddFolder("brand");

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ImportMediaFromUrlTool(), services, new()
        {
            ["url"] = "https://example.com/press/Company%20Logo.png?size=large&token=abc",
            ["folder"] = "brand",
        });

        // Assert
        var json = AgentToolTestContext.ReadJson(result);
        var file = json.GetProperty("file");

        Assert.True(json.GetProperty("imported").GetBoolean());
        Assert.False(json.GetProperty("replaced").GetBoolean());
        Assert.Equal("brand/Company Logo.png", file.GetProperty("path").GetString());
        Assert.Equal(9, file.GetProperty("size").GetInt64());
        Assert.Equal("https://example.com/press/Company%20Logo.png", json.GetProperty("source").GetString());
        Assert.DoesNotContain("token", result, StringComparison.Ordinal);
        Assert.Equal(new[] { "create:brand/Company Logo.png" }, harness.Store.Changes);
        Assert.Equal("png-bytes", harness.Store.ReadText("brand/Company Logo.png"));
        Assert.Equal("https://example.com/press/Company%20Logo.png?size=large&token=abc", Assert.Single(harness.Requests).AbsoluteUri);
        Assert.All(harness.TempFiles, path => Assert.False(File.Exists(path)));
    }

    [Fact]
    public async Task ImportMediaFromUrl_WithAFileName_StoresTheFileUnderThatNameInTheRootFolder()
    {
        // Arrange
        var harness = new MediaToolHarness();

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ImportMediaFromUrlTool(), services, new()
        {
            ["url"] = "https://example.com/download?id=42",
            ["fileName"] = "some/folder/report.png",
        });

        // Assert
        Assert.Equal("report.png", AgentToolTestContext.ReadJson(result).GetProperty("file").GetProperty("path").GetString());
        Assert.Equal(new[] { "create:report.png" }, harness.Store.Changes);
    }

    [Fact]
    public async Task ImportMediaFromUrl_ReplacesAnExistingFileOnlyWhenOverwriteIsSet()
    {
        // Arrange
        var harness = new MediaToolHarness();

        harness.Store.AddFile("brand/logo.png", "old");

        using var services = harness.Build();

        var arguments = new Dictionary<string, object>
        {
            ["url"] = "https://example.com/logo.png",
            ["folder"] = "brand",
        };

        // Act
        var refused = await AgentToolTestContext.InvokeAsync(new ImportMediaFromUrlTool(), services, arguments);
        var requestsAfterRefusal = harness.Requests.Count;

        arguments["overwrite"] = true;

        var replaced = await AgentToolTestContext.InvokeAsync(new ImportMediaFromUrlTool(), services, arguments);

        // Assert
        Assert.StartsWith("Nothing was imported: the media file 'brand/logo.png' already exists.", refused, StringComparison.Ordinal);
        Assert.Equal(0, requestsAfterRefusal);
        Assert.True(AgentToolTestContext.ReadJson(replaced).GetProperty("replaced").GetBoolean());
        Assert.Equal(new[] { "replace:brand/logo.png" }, harness.Store.Changes);
        Assert.Equal("png-bytes", harness.Store.ReadText("brand/logo.png"));
    }

    [Theory]
    [InlineData("https://example.com/tool.exe", null, null, "the extension '.exe' is not allowed on this site")]
    [InlineData("https://example.com/logo.png", "nowhere", null, "there is no media folder 'nowhere'")]
    [InlineData("https://example.com/download?id=42", null, null, "Give fileName")]
    [InlineData("https://example.com/logo.png", "../outside", null, "is not a media path")]
    [InlineData("https://example.com/logo.png", null, "logo", "Give fileName")]
    [InlineData("ftp://example.com/logo.png", null, null, "Only http and https addresses can be imported.")]
    [InlineData("logo.png", null, null, "The url must be a complete address")]
    public async Task ImportMediaFromUrl_WhenTheArgumentsCannotBeUsed_SendsNoRequestAndStoresNothing(string url, string folder, string fileName, string expected)
    {
        // Arrange
        var harness = new MediaToolHarness();

        using var services = harness.Build();

        var arguments = new Dictionary<string, object>
        {
            ["url"] = url,
        };

        if (folder is not null)
        {
            arguments["folder"] = folder;
        }

        if (fileName is not null)
        {
            arguments["fileName"] = fileName;
        }

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ImportMediaFromUrlTool(), services, arguments);

        // Assert
        Assert.StartsWith("Nothing was imported:", result, StringComparison.Ordinal);
        Assert.Contains(expected, result, StringComparison.Ordinal);
        Assert.Empty(harness.Requests);
        Assert.Empty(harness.Store.Changes);
    }

    [Theory]
    [InlineData("http://localhost/logo.png")]
    [InlineData("http://127.0.0.1:8080/logo.png")]
    [InlineData("http://10.1.2.3/logo.png")]
    [InlineData("http://192.168.1.10/logo.png")]
    [InlineData("http://169.254.169.254/latest/meta-data/logo.png")]
    [InlineData("http://[::1]/logo.png")]
    [InlineData("https://user:secret@example.com/logo.png")]
    public async Task ImportMediaFromUrl_ForAnAddressOnTheSitesOwnNetworkOrWithCredentials_SendsNoRequest(string url)
    {
        // Arrange
        var harness = new MediaToolHarness();

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ImportMediaFromUrlTool(), services, new()
        {
            ["url"] = url,
        });

        // Assert
        Assert.StartsWith("Nothing was imported:", result, StringComparison.Ordinal);
        Assert.Empty(harness.Requests);
        Assert.Empty(harness.Store.Changes);
    }

    [Fact]
    public async Task ImportMediaFromUrl_WhenTheHostResolvesToAnInternalAddress_SendsNoRequest()
    {
        // Arrange
        var harness = new MediaToolHarness
        {
            ResolveHost = _ => [MediaToolHarness.PublicAddress, IPAddress.Parse("10.0.0.5")],
        };

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ImportMediaFromUrlTool(), services, new()
        {
            ["url"] = "https://files.example.com/logo.png",
        });

        // Assert
        Assert.Contains("on the site's own network", result, StringComparison.Ordinal);
        Assert.Empty(harness.Requests);
        Assert.Empty(harness.Store.Changes);
    }

    [Fact]
    public async Task ImportMediaFromUrl_WhenTheFileIsLargerThanTheUploadLimit_StoresNothing()
    {
        // Arrange
        var harness = new MediaToolHarness
        {
            Respond = _ => MediaToolHarness.CreateResponse(new string('a', 1001), "image/png"),
        };

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ImportMediaFromUrlTool(), services, new()
        {
            ["url"] = "https://example.com/huge.png",
        });

        // Assert
        Assert.Contains("larger than the site's upload limit of 1000 bytes", result, StringComparison.Ordinal);
        Assert.Empty(harness.Store.Changes);
    }

    [Fact]
    public async Task ImportMediaFromUrl_WhenTheAddressReturnsAWebPageInPlaceOfTheFile_StoresNothing()
    {
        // Arrange
        var harness = new MediaToolHarness
        {
            Respond = _ => MediaToolHarness.CreateResponse("<html>Sign in</html>", "text/html"),
        };

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ImportMediaFromUrlTool(), services, new()
        {
            ["url"] = "https://example.com/private/logo.png",
        });

        // Assert
        Assert.Contains("returned a web page, not a '.png' file", result, StringComparison.Ordinal);
        Assert.Empty(harness.Store.Changes);
        Assert.All(harness.TempFiles, path => Assert.False(File.Exists(path)));
    }

    [Fact]
    public async Task ImportMediaFromUrl_WithARestrictedExtension_StoresTheFileWithoutAPermissionCheck()
    {
        // Arrange
        var harness = new MediaToolHarness
        {
            Respond = _ => MediaToolHarness.CreateResponse("<svg/>", "image/svg+xml"),
        };

        harness.Refuse(MediaPermissions.UploadRestrictedMedia);

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ImportMediaFromUrlTool(), services, new()
        {
            ["url"] = "https://example.com/icon.svg",
        });

        // Assert
        Assert.True(AgentToolTestContext.ReadJson(result).GetProperty("imported").GetBoolean());
        Assert.Equal(new[] { "create:icon.svg" }, harness.Store.Changes);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Fact]
    public async Task ImportMediaFromUrl_WhenNobodyIsSignedIn_StoresTheFile()
    {
        // Arrange
        var harness = new MediaToolHarness
        {
            SignedIn = false,
            Authorize = (_, _) => false,
        };

        harness.Store.AddFolder("mediafields/BlogPost");

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ImportMediaFromUrlTool(), services, new()
        {
            ["url"] = "https://example.com/logo.png",
            ["folder"] = "mediafields/BlogPost",
        });

        // Assert
        Assert.True(AgentToolTestContext.ReadJson(result).GetProperty("imported").GetBoolean());
        Assert.Equal(new[] { "create:mediafields/BlogPost/logo.png" }, harness.Store.Changes);
    }

    [Fact]
    public async Task ImportMediaFromUrl_NormalizesTheFileNameAsAnUploadDoes()
    {
        // Arrange
        var normalizer = new Mock<IMediaNameNormalizerService>();

        normalizer
            .Setup(service => service.NormalizeFileName(It.IsAny<string>()))
            .Returns((string name) => name.ToLowerInvariant().Replace(' ', '-'));

        var harness = new MediaToolHarness
        {
            Configure = collection => collection.AddSingleton(normalizer.Object),
        };

        using var services = harness.Build();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ImportMediaFromUrlTool(), services, new()
        {
            ["url"] = "https://example.com/Company%20Logo.PNG",
        });

        // Assert
        Assert.Equal("company-logo.png", AgentToolTestContext.ReadJson(result).GetProperty("file").GetProperty("path").GetString());
    }

    private sealed class RefusingFileEventHandler : IFileEventHandler
    {
        private readonly string _reason;

        public RefusingFileEventHandler(string reason)
        {
            _reason = reason;
        }

        public Task<FileCreatingResult> CreatingAsync(FileCreatingContext context, Stream stream, CancellationToken cancellationToken = default)
            => Task.FromResult(FileCreatingResult.Failed(stream, new ResultError { Message = new LocalizedString(_reason, _reason) }));

        public Task CreatedAsync(IFileStoreEntry fileInfo, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }
}
