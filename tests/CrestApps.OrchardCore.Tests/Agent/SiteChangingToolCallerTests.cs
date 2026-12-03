using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using CrestApps.OrchardCore.AI.Agent.Features;
using CrestApps.OrchardCore.AI.Agent.Recipes;
using CrestApps.OrchardCore.AI.Agent.Tenants;
using CrestApps.OrchardCore.AI.Core;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Email;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Removing;
using OrchardCore.Modules;
using OrchardCore.Recipes.Services;
using OrchardCore.Security.Permissions;
using OrchardCore.Setup.Services;

namespace CrestApps.OrchardCore.Tests.Agent;

/// <summary>
/// The tools that change tenants, features and content definitions, and the one that runs a recipe, act for the person
/// in the chat: each refuses a caller who is not signed in, and one who lacks the permission its admin page asks for,
/// before it reads an argument or asks for a service, and carries on as before for a caller who holds it.
/// </summary>
public sealed class SiteChangingToolCallerTests
{
    private const string NotInThisTenant = "This function is not supported in this tenant. It can only be used in the default tenant.";

    private const string NoName = "Unable to find a name argument in the function arguments.";

    private const string NoFeatureIds = "Unable to find a featureIds argument in the function arguments.";

    public static TheoryData<string, string, string> Tools => new()
    {
        { CreateTenantTool.TheName, "ManageTenants", NotInThisTenant },
        { SetupTenantTool.TheName, "ManageTenants", NotInThisTenant },
        { EnableTenantTool.TheName, "ManageTenants", NotInThisTenant },
        { DisableTenantTool.TheName, "ManageTenants", NotInThisTenant },
        { ReloadTenantTool.TheName, "ManageTenants", NotInThisTenant },
        { RemoveTenantTool.TheName, "ManageTenants", NotInThisTenant },
        { EnableFeatureTool.TheName, "ManageFeatures", NoFeatureIds },
        { DisableFeatureTool.TheName, "ManageFeatures", NoFeatureIds },
        { ExecuteStartupRecipesTool.TheName, "ManageRecipes", "Unable to find a recipeName argument in the function arguments." },
        { RemoveContentTypeDefinitionsTool.TheName, "EditContentTypes", NoName },
        { RemoveContentPartDefinitionsTool.TheName, "EditContentTypes", NoName },
    };

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenNobodyIsSignedIn_RefusesWithoutAnyCheck(string toolName, string permission, string answer)
    {
        // Arrange: none of the tool's own services is registered, so going past the check would throw.
        _ = permission;
        _ = answer;

        using var services = AgentToolTestContext.CreateServices(signedIn: false).BuildServiceProvider();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(Create(toolName), services);

        // Assert
        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenTheCallerLacksThePermissionOfTheAdminPage_RefusesBeforeDoingAnything(string toolName, string permission, string answer)
    {
        // Arrange: none of the tool's own services is registered, so going past the check would throw.
        _ = answer;

        using var services = AgentToolTestContext.CreateServices(authorize: (asked, _) => asked.Name != permission).BuildServiceProvider();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(Create(toolName), services);

        // Assert
        var check = Assert.Single(services.GetRequiredService<FakeAuthorizationService>().Checks);

        Assert.Equal(AIToolCallerAuthorization.NotAllowedMessage, result);
        Assert.Equal(permission, check.Permission);
        Assert.Null(check.Resource);
    }

    [Theory]
    [MemberData(nameof(Tools))]
    public async Task InvokeAsync_WhenTheCallerHoldsOnlyThatPermission_CarriesOn(string toolName, string permission, string answer)
    {
        // Arrange: a tenant other than Default and no arguments, so each tool stops at the first check of its own.
        using var services = CreateToolServices((asked, _) => asked.Name == permission);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(Create(toolName), services);

        // Assert
        Assert.Equal(answer, result);
    }

    private static AIFunction Create(string toolName)
        => toolName switch
        {
            CreateTenantTool.TheName => new CreateTenantTool(),
            SetupTenantTool.TheName => new SetupTenantTool(),
            EnableTenantTool.TheName => new EnableTenantTool(),
            DisableTenantTool.TheName => new DisableTenantTool(),
            ReloadTenantTool.TheName => new ReloadTenantTool(),
            RemoveTenantTool.TheName => new RemoveTenantTool(),
            EnableFeatureTool.TheName => new EnableFeatureTool(),
            DisableFeatureTool.TheName => new DisableFeatureTool(),
            ExecuteStartupRecipesTool.TheName => new ExecuteStartupRecipesTool(),
            RemoveContentTypeDefinitionsTool.TheName => new RemoveContentTypeDefinitionsTool(),
            RemoveContentPartDefinitionsTool.TheName => new RemoveContentPartDefinitionsTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, "The test does not know this tool."),
        };

    // Every service one of the tools asks for before its first own check.
    private static ServiceProvider CreateToolServices(Func<Permission, object, bool> authorize)
    {
        var services = AgentToolTestContext.CreateServices(authorize: authorize);

        services.AddLogging();
        services.AddOptions<IdentityOptions>();
        services.AddSingleton(new ShellSettings { Name = "tenant1" });
        services.AddSingleton(Mock.Of<IShellHost>());
        services.AddSingleton(Mock.Of<IShellSettingsManager>());
        services.AddSingleton(Mock.Of<IShellRemovalManager>());
        services.AddSingleton(Mock.Of<IShellFeaturesManager>());
        services.AddSingleton(Mock.Of<ISetupService>());
        services.AddSingleton(Mock.Of<IEmailAddressValidator>());
        services.AddSingleton(Mock.Of<IClock>());
        services.AddSingleton(Mock.Of<IRecipeExecutor>());
        services.AddSingleton(Mock.Of<IContentDefinitionManager>());

        return services.BuildServiceProvider();
    }
}
