using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI;
using CrestApps.OrchardCore.AI.Agent.Contents;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Json;

namespace CrestApps.OrchardCore.Tests.Agent.Contents;

/// <summary>
/// FW5: a module can tell createOrUpdateContentItem not to change one of its parts, and which tools change it instead.
/// The content tool refuses a change to that part before it asks for a draft, names the tools the site has, and still
/// saves an item whose payload leaves the part out or sends it unchanged.
/// </summary>
public sealed class ContentPartGuardTests
{
    private const string ItemId = "course-1";

    [Fact]
    public async Task ChangingAGuardedPart_IsRefusedWithTheToolsAndNoDraftIsQueued()
    {
        // Arrange
        var (services, contentManager) = Build(registeredTools: ["saveCourseSettings", "setCourseStaff"]);

        // Act
        var result = await InvokeAsync(services, $$$"""{"ContentItemId":"{{{ItemId}}}","ContentType":"Course","CoursePart":{"EnrollmentMode":"Closed"}}""");

        // Assert
        Assert.StartsWith("Nothing was saved:", result, StringComparison.Ordinal);
        Assert.Contains("CoursePart", result, StringComparison.Ordinal);
        Assert.Contains("saveCourseSettings or setCourseStaff", result, StringComparison.Ordinal);
        Assert.Contains("the course editor checks who may change it", result, StringComparison.Ordinal);
        contentManager.Verify(manager => manager.GetAsync(ItemId, It.Is<VersionOptions>(options => options != null && options.IsDraftRequired)), Times.Never);
        contentManager.Verify(manager => manager.UpdateAsync(It.IsAny<ContentItem>()), Times.Never);
    }

    [Fact]
    public async Task OnlyTheRegisteredTools_AreNamed_AndWithoutAnyTheEditPageIs()
    {
        // Arrange
        var (someServices, _) = Build(registeredTools: ["saveCourseSettings"]);
        var (noServices, _) = Build(registeredTools: []);
        const string payload = $$$"""{"ContentItemId":"{{{ItemId}}}","ContentType":"Course","CoursePart":{"EnrollmentMode":"Closed"}}""";

        // Act
        var some = await InvokeAsync(someServices, payload);
        var none = await InvokeAsync(noServices, payload);

        // Assert
        Assert.Contains("Use saveCourseSettings instead", some, StringComparison.Ordinal);
        Assert.DoesNotContain("setCourseStaff", some, StringComparison.Ordinal);
        Assert.Contains("edit page", none, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APayloadThatLeavesTheGuardedPartOut_OrSendsItUnchanged_IsNotRefused()
    {
        // Arrange
        var (leftOutServices, leftOutManager) = Build(registeredTools: ["saveCourseSettings"]);
        var (unchangedServices, unchangedManager) = Build(registeredTools: ["saveCourseSettings"]);

        // Act
        var leftOut = await InvokeAsync(leftOutServices, $$$"""{"ContentItemId":"{{{ItemId}}}","ContentType":"Course","TitlePart":{"Title":"New title"}}""");
        var unchanged = await InvokeAsync(unchangedServices, $$$"""{"ContentItemId":"{{{ItemId}}}","ContentType":"Course","TitlePart":{"Title":"New title"},"CoursePart":{"EnrollmentMode":"Open"}}""");

        // Assert: the guard let both through to the draft; the payload check of the harness stops them after it.
        Assert.DoesNotContain("Nothing was saved", leftOut, StringComparison.Ordinal);
        Assert.DoesNotContain("Nothing was saved", unchanged, StringComparison.Ordinal);
        leftOutManager.Verify(manager => manager.GetAsync(ItemId, It.Is<VersionOptions>(options => options != null && options.IsDraftRequired)), Times.Once);
        unchangedManager.Verify(manager => manager.GetAsync(ItemId, It.Is<VersionOptions>(options => options != null && options.IsDraftRequired)), Times.Once);
    }

    [Fact]
    public async Task ANamedPart_IsMatchedByItsPartDefinition()
    {
        // Arrange: the type attaches CoursePart under the name "Settings".
        var (services, _) = Build(registeredTools: ["saveCourseSettings"], partName: "Settings");

        // Act
        var result = await InvokeAsync(services, $$$"""{"ContentItemId":"{{{ItemId}}}","ContentType":"Course","Settings":{"EnrollmentMode":"Closed"}}""");

        // Assert
        Assert.StartsWith("Nothing was saved:", result, StringComparison.Ordinal);
        Assert.Contains("Settings", result, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ANewItemThatSetsAGuardedPart_IsRefused()
    {
        // Arrange
        var (services, contentManager) = Build(registeredTools: ["saveCourseSettings"]);

        // Act
        var result = await InvokeAsync(services, """{"ContentType":"Course","CoursePart":{"EnrollmentMode":"Closed"}}""");

        // Assert
        Assert.StartsWith("Nothing was saved:", result, StringComparison.Ordinal);
        contentManager.Verify(manager => manager.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>()), Times.Never);
    }

    [Fact]
    public async Task APartNoModuleGuards_IsNotRefused()
    {
        // Arrange: the guard is for another part.
        var (services, _) = Build(registeredTools: ["saveCourseSettings"], guardedPart: "ProductPart");

        // Act
        var result = await InvokeAsync(services, $$$"""{"ContentItemId":"{{{ItemId}}}","ContentType":"Course","CoursePart":{"EnrollmentMode":"Closed"}}""");

        // Assert
        Assert.DoesNotContain("Nothing was saved", result, StringComparison.Ordinal);
    }

    [Fact]
    public void TwoModulesGuardingOnePart_KeepTheToolsAndReasonsOfBoth()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddAIContentPartGuard("ProductPart", "the product editor checks prices", "saveProduct");
        services.AddAIContentPartGuard("productPart", "markets are set per product", "setProductMarkets", "saveProduct");
        var options = services.BuildServiceProvider().GetRequiredService<Microsoft.Extensions.Options.IOptions<AIContentPartGuardOptions>>().Value;

        // Assert
        var guard = Assert.Single(options.Parts.Values);
        Assert.Equal(["saveProduct", "setProductMarkets"], guard.ToolNames);
        Assert.Contains("checks prices", guard.Reason, StringComparison.Ordinal);
        Assert.Contains("per product", guard.Reason, StringComparison.Ordinal);
    }

    private static async Task<string> InvokeAsync(IServiceProvider services, string payload)
    {
        var result = await new CreateOrUpdateContentTool().InvokeAsync(new AIFunctionArguments(new Dictionary<string, object>
        {
            ["contentItem"] = payload,
            ["isDraft"] = true,
        })
        {
            Services = services,
        }, TestContext.Current.CancellationToken);

        return result?.ToString();
    }

    private static (IServiceProvider Services, Mock<IContentManager> ContentManager) Build(string[] registeredTools, string partName = "CoursePart", string guardedPart = "CoursePart")
    {
        var definition = new ContentTypeDefinition(
            "Course",
            "Course",
            [
                new ContentTypePartDefinition("TitlePart", new ContentPartDefinition("TitlePart", [], []), []),
                new ContentTypePartDefinition(partName, new ContentPartDefinition("CoursePart", [], []), []),
            ],
            []);

        foreach (var part in definition.Parts)
        {
            part.ContentTypeDefinition = definition;
        }

        var stored = JsonSerializer.Deserialize<ContentItem>(
            $$$"""{"ContentItemId":"{{{ItemId}}}","ContentItemVersionId":"v1","ContentType":"Course","TitlePart":{"Title":"Old title"},"{{{partName}}}":{"EnrollmentMode":"Open"}}""",
            new DocumentJsonSerializerOptions().SerializerOptions);

        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync(ItemId, It.Is<VersionOptions>(options => options != null && options.IsLatest))).ReturnsAsync(stored);
        contentManager.Setup(manager => manager.GetAsync(ItemId, It.Is<VersionOptions>(options => options != null && options.IsDraftRequired))).ReturnsAsync(stored);

        var contentDefinitionManager = new Mock<IContentDefinitionManager>();
        contentDefinitionManager.Setup(manager => manager.GetTypeDefinitionAsync("Course")).ReturnsAsync(definition);

        var services = AgentToolTestContext.CreateServices();

        services
            .AddSingleton<ILogger<CreateOrUpdateContentTool>>(NullLogger<CreateOrUpdateContentTool>.Instance)
            .AddSingleton<IContentItemPayloadAssistanceService>(new RefusingPayloadCheck())
            .AddSingleton(contentManager.Object)
            .AddSingleton(contentDefinitionManager.Object);

        services.AddAIContentPartGuard(guardedPart, "the course editor checks who may change it", "saveCourseSettings", "setCourseStaff");

        foreach (var toolName in registeredTools)
        {
            services.AddCoreAITool<CreateOrUpdateContentTool>(toolName);
        }

        return (services.BuildServiceProvider(), contentManager);
    }

    // Stops a call that got past the guard at the payload check, so the tests need no content preparation.
    private sealed class RefusingPayloadCheck : IContentItemPayloadAssistanceService
    {
        public ValueTask<ContentItemPayloadValidationResult> ValidateAsync(ContentTypeDefinition contentDefinition, JsonNode inputNode, CancellationToken cancellationToken = default)
            => ValueTask.FromResult(new ContentItemPayloadValidationResult(false, ["Stopped by the test after the guard."], [], "guidance"));

        public ValueTask<string> GetGuidanceAsync(ContentTypeDefinition contentDefinition, CancellationToken cancellationToken = default)
            => ValueTask.FromResult("guidance");
    }
}
