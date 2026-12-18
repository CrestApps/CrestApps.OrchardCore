using System.Text.Json;
using CrestApps.OrchardCore.AI.Agent.Media;
using CrestApps.OrchardCore.AI.Agent.Shortcodes;
using CrestApps.OrchardCore.Tests.Agent.Media;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Media;
using OrchardCore.Shortcodes.Services;

namespace CrestApps.OrchardCore.Tests.Agent;

/// <summary>
/// The tools for the media library check no permission: anyone who may use the profile that includes them, a visitor
/// who is not signed in included, may run them. Each JSON schema takes no argument it does not declare and describes
/// each argument.
/// </summary>
public sealed class OrchardMediaToolCallerTests
{
    public static TheoryData<string> ToolNames =>
    [
        ListMediaFilesTool.TheName,
        GetMediaFileTool.TheName,
        ImportMediaFromUrlTool.TheName,
        MoveMediaFilesTool.TheName,
        DeleteMediaTool.TheName,
        ListShortcodesTool.TheName,
    ];

    [Theory]
    [InlineData(ListMediaFilesTool.TheName)]
    [InlineData(GetMediaFileTool.TheName)]
    public async Task InvokeAsync_WhenNobodyIsSignedInAndNoPermissionIsGranted_ReadsTheMediaLibrary(string toolName)
    {
        // Arrange
        var doubles = new Doubles(signedIn: false);

        doubles.Harness.Authorize = (_, _) => false;

        using var services = doubles.BuildServices();

        var (tool, arguments) = CreateTool(toolName);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(tool, services, arguments);

        // Assert
        Assert.Contains("brand/logo.png", result, StringComparison.Ordinal);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
        doubles.VerifyNothingChangedOrFetched();
    }

    [Fact]
    public async Task ListShortcodes_ForASignedInCaller_ChecksNoPermissionAsTheShortcodePickerDoes()
    {
        // Arrange
        var doubles = new Doubles(signedIn: true);

        doubles.Harness.Authorize = (_, _) => false;

        using var services = doubles.BuildServices();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new ListShortcodesTool(), services);

        // Assert
        Assert.Equal(0, AgentToolTestContext.ReadJson(result).GetProperty("total").GetInt32());
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Theory]
    [MemberData(nameof(ToolNames))]
    public void JsonSchema_ClosesTheArgumentsAndDescribesEachOne(string toolName)
    {
        // Arrange
        var (tool, _) = CreateTool(toolName);

        // Act
        var schema = tool.JsonSchema;

        // Assert
        Assert.Equal(toolName, tool.Name);
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        AssertClosedAndDescribed(schema);
    }

    private static void AssertClosedAndDescribed(JsonElement schema)
    {
        Assert.Equal(JsonValueKind.False, schema.GetProperty("additionalProperties").ValueKind);
        Assert.Equal(JsonValueKind.Array, schema.GetProperty("required").ValueKind);

        var properties = schema.GetProperty("properties").EnumerateObject().ToList();

        Assert.All(properties, property => Assert.False(string.IsNullOrWhiteSpace(property.Value.GetProperty("description").GetString())));
        Assert.All(schema.GetProperty("required").EnumerateArray(), required => Assert.Contains(properties, property => property.Name == required.GetString()));

        // The objects of an array argument are closed and described too.
        foreach (var property in properties)
        {
            if (property.Value.TryGetProperty("items", out var items) && items.GetProperty("type").GetString() == "object")
            {
                AssertClosedAndDescribed(items);
            }
        }
    }

    private static (AIFunction Tool, Dictionary<string, object> Arguments) CreateTool(string toolName)
    {
        return toolName switch
        {
            ListMediaFilesTool.TheName => (new ListMediaFilesTool(), new() { ["path"] = "brand" }),
            GetMediaFileTool.TheName => (new GetMediaFileTool(), new() { ["path"] = "brand/logo.png", ["includeText"] = true }),
            ImportMediaFromUrlTool.TheName => (new ImportMediaFromUrlTool(), new() { ["url"] = "https://example.com/new.png", ["folder"] = "brand" }),
            MoveMediaFilesTool.TheName => (new MoveMediaFilesTool(), new() { ["action"] = "move", ["files"] = """[{ "path": "brand/logo.png", "newPath": "brand/logo-new.png" }]""" }),
            DeleteMediaTool.TheName => (new DeleteMediaTool(), new() { ["paths"] = new[] { "brand/logo.png" } }),
            ListShortcodesTool.TheName => (new ListShortcodesTool(), []),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "The tool has no test arguments."),
        };
    }

    /// <summary>
    /// The services the tools use, with a media library that holds one file. The media cache and the shortcode catalog
    /// are strict, the media store records every change and the downloader records every request, so a refused call
    /// that still read the shortcodes, changed a file, purged the cache or fetched an address fails the test.
    /// </summary>
    private sealed class Doubles
    {
        private readonly Mock<IMediaFileStoreCache> _mediaFileStoreCache = new(MockBehavior.Strict);
        private readonly Mock<IShortcodeDescriptorManager> _shortcodeDescriptorManager = new();

        public Doubles(bool signedIn)
        {
            Harness.SignedIn = signedIn;
            Harness.Store.AddFile("brand/logo.png");
            Harness.Configure = services =>
            {
                services.AddSingleton(_mediaFileStoreCache.Object);
                services.AddSingleton(_shortcodeDescriptorManager.Object);
            };

            _shortcodeDescriptorManager.Setup(manager => manager.GetShortcodeDescriptors()).ReturnsAsync([]);
        }

        public MediaToolHarness Harness { get; } = new();

        public ServiceProvider BuildServices()
            => Harness.Build();

        public void VerifyNothingChangedOrFetched()
        {
            Assert.Empty(Harness.Store.Changes);
            Assert.Empty(Harness.Requests);
            _mediaFileStoreCache.VerifyNoOtherCalls();
            _shortcodeDescriptorManager.VerifyNoOtherCalls();
        }
    }
}
