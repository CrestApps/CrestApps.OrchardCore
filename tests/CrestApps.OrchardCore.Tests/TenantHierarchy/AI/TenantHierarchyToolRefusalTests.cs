using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.TenantHierarchy;
using CrestApps.OrchardCore.TenantHierarchy.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy.AI;

/// <summary>
/// Every tenant hierarchy tool refuses a tenant that is not the one the admin action it mirrors runs in, and any argument
/// it does not declare, without checking a permission. The tools check no permission at all; the parent and platform
/// tool tests show them running for callers who are not signed in or hold no permission.
/// </summary>
public sealed class TenantHierarchyToolRefusalTests
{
    public static TheoryData<string> ParentTools => new()
    {
        ListChildTenantsTool.TheName,
        SaveChildTenantTool.TheName,
        ChangeChildTenantStateTool.TheName,
        RemoveChildTenantTool.TheName,
        RestoreChildTenantTool.TheName,
        RetryChildTenantSetupTool.TheName,
        DiscardChildTenantTool.TheName,
        ListChildTenantFeaturesTool.TheName,
        SetChildTenantFeaturesTool.TheName,
        ListChildTenantAccessGrantsTool.TheName,
        GrantChildTenantAccessTool.TheName,
        RevokeChildTenantAccessTool.TheName,
    };

    public static TheoryData<string> PlatformTools => new()
    {
        GetTenantHierarchyOverviewTool.TheName,
        SaveParentTenantTool.TheName,
        ChangeParentTenantStateTool.TheName,
        UnmakeParentTenantTool.TheName,
        RemoveParentTenantTool.TheName,
        MoveChildTenantTool.TheName,
        DetachChildTenantTool.TheName,
    };

    [Theory]
    [MemberData(nameof(ParentTools))]
    public async Task ParentTool_RefusesATenantThatIsNotAParent(string toolName)
    {
        // Arrange: nobody is signed in, which the tools do not refuse.
        var services = AgentToolTestContext.CreateServices(signedIn: false).AddSingleton(TestShellSettings.Ordinary("shop")).BuildServiceProvider();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(CreateTool(toolName), services, []);

        // Assert
        Assert.Contains("not a parent tenant", result, StringComparison.Ordinal);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Theory]
    [MemberData(nameof(PlatformTools))]
    public async Task PlatformTool_RefusesATenantThatIsNotTheDefaultTenant(string toolName)
    {
        // Arrange: nobody is signed in, which the tools do not refuse.
        var services = AgentToolTestContext.CreateServices(signedIn: false).AddSingleton(TestShellSettings.Parent("firm")).BuildServiceProvider();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(CreateTool(toolName), services, []);

        // Assert
        Assert.Contains("Default tenant only", result, StringComparison.Ordinal);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    [Theory]
    [InlineData(SaveChildTenantTool.TheName, "host")]
    [InlineData(SaveChildTenantTool.TheName, "requestUrlPrefix")]
    [InlineData(SaveChildTenantTool.TheName, "connectionString")]
    [InlineData(SaveChildTenantTool.TheName, "databaseProvider")]
    [InlineData(SaveChildTenantTool.TheName, "featureProfile")]
    [InlineData(SaveParentTenantTool.TheName, "connectionString")]
    [InlineData(SaveParentTenantTool.TheName, "host")]
    public async Task WriteTool_RefusesAnArgumentItDoesNotDeclare(string toolName, string argument)
    {
        // Arrange: the caller holds no permission, which the tools do not check.
        var services = Build(toolName, signedIn: true);

        // Act
        var result = await AgentToolTestContext.InvokeAsync(CreateTool(toolName), services, new()
        {
            ["displayName"] = "Bella's Bakery",
            [argument] = "Server=db;Password=hunter2",
        });

        // Assert
        Assert.Contains($"'{argument}' is not an argument", result, StringComparison.Ordinal);
        Assert.Empty(services.GetRequiredService<FakeAuthorizationService>().Checks);
    }

    internal static AIFunction CreateTool(string toolName)
        => toolName switch
        {
            ListChildTenantsTool.TheName => new ListChildTenantsTool(),
            SaveChildTenantTool.TheName => new SaveChildTenantTool(),
            ChangeChildTenantStateTool.TheName => new ChangeChildTenantStateTool(),
            RemoveChildTenantTool.TheName => new RemoveChildTenantTool(),
            RestoreChildTenantTool.TheName => new RestoreChildTenantTool(),
            RetryChildTenantSetupTool.TheName => new RetryChildTenantSetupTool(),
            DiscardChildTenantTool.TheName => new DiscardChildTenantTool(),
            ListChildTenantFeaturesTool.TheName => new ListChildTenantFeaturesTool(),
            SetChildTenantFeaturesTool.TheName => new SetChildTenantFeaturesTool(),
            ListChildTenantAccessGrantsTool.TheName => new ListChildTenantAccessGrantsTool(),
            GrantChildTenantAccessTool.TheName => new GrantChildTenantAccessTool(),
            RevokeChildTenantAccessTool.TheName => new RevokeChildTenantAccessTool(),
            GetTenantHierarchyOverviewTool.TheName => new GetTenantHierarchyOverviewTool(),
            SaveParentTenantTool.TheName => new SaveParentTenantTool(),
            ChangeParentTenantStateTool.TheName => new ChangeParentTenantStateTool(),
            UnmakeParentTenantTool.TheName => new UnmakeParentTenantTool(),
            RemoveParentTenantTool.TheName => new RemoveParentTenantTool(),
            MoveChildTenantTool.TheName => new MoveChildTenantTool(),
            DetachChildTenantTool.TheName => new DetachChildTenantTool(),
            _ => throw new ArgumentOutOfRangeException(nameof(toolName), toolName, null),
        };

    private static ServiceProvider Build(string toolName, bool signedIn)
    {
        var isPlatform = toolName is GetTenantHierarchyOverviewTool.TheName or SaveParentTenantTool.TheName or ChangeParentTenantStateTool.TheName
            or UnmakeParentTenantTool.TheName or RemoveParentTenantTool.TheName or MoveChildTenantTool.TheName or DetachChildTenantTool.TheName;
        ShellSettings settings = isPlatform ? TestShellSettings.Default() : TestShellSettings.Parent("firm");

        return AgentToolTestContext.CreateServices(signedIn, (_, _) => false)
            .AddSingleton(settings)
            .BuildServiceProvider();
    }
}
