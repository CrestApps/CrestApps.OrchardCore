using System.Security.Claims;
using CrestApps.OrchardCore.Users.AccessReview;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.AuditTrail.Services;
using OrchardCore.AuditTrail.Services.Models;
using OrchardCore.Environment.Extensions.Features;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;

namespace CrestApps.OrchardCore.Tests.Users;

/// <summary>
/// Role, feature and settings changes, which Orchard Core's own Audit Trail features do not record, are written to the
/// Audit Trail as the person who made them (security gap G7).
/// </summary>
public sealed class SecurityConfigurationAuditTrailTests
{
    [Fact]
    public async Task RoleAndFeatureChanges_AreRecorded_WithTheRolesPermissions()
    {
        var recorded = new List<AuditTrailContext<SecurityConfigurationAuditData>>();
        var manager = Manager(recorded);
        var roles = new Mock<IRoleService>();
        roles.Setup(service => service.GetRoleClaimsAsync("Editor", It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Claim(Permission.ClaimType, "ViewAgreements"), new Claim(Permission.ClaimType, "ManageAgreements"), new Claim("other", "x")]);
        var services = new ServiceCollection().AddSingleton(roles.Object).BuildServiceProvider();
        var handler = new SecurityConfigurationAuditTrailHandler(new SecurityConfigurationAuditTrailRecorder(manager, SignedIn()), roles: new Lazy<IRoleService>(services.GetService<IRoleService>));
        var feature = Mock.Of<IFeatureInfo>(info => info.Id == "OrchardCore.Workflows");

        await handler.RoleCreatedAsync("Editor");
        await handler.RoleUpdatedAsync("Editor");
        await handler.RoleRemovedAsync("Editor");
        await handler.EnablingAsync(feature);
        await handler.DisablingAsync(feature);

        Assert.Equal(
            [
                SecurityConfigurationAuditTrailEvents.RoleCreated, SecurityConfigurationAuditTrailEvents.RoleUpdated, SecurityConfigurationAuditTrailEvents.RoleRemoved,
                SecurityConfigurationAuditTrailEvents.FeatureEnabled, SecurityConfigurationAuditTrailEvents.FeatureDisabled,
            ],
            recorded.Select(context => context.Name));
        Assert.Equal(["ManageAgreements", "ViewAgreements"], recorded[1].AuditTrailEventItem.Permissions);
        Assert.Equal("OrchardCore.Workflows", recorded[3].AuditTrailEventItem.Name);
        Assert.All(recorded, context => Assert.Equal(("user-1", "pat", SecurityConfigurationAuditTrailEvents.CategoryName), (context.UserId, context.UserName, context.Category)));
    }

    [Fact]
    public async Task SavedSettings_AreRecorded_OnlyWhenThePostWasValid()
    {
        var recorded = new List<AuditTrailContext<SecurityConfigurationAuditData>>();
        var manager = Manager(recorded);
        var invalid = new ModelStateDictionary();
        invalid.AddModelError("x", "bad");

        await SiteSettingsAuditTrailDisplayDriver.RecordIfSavedAsync(manager, new ModelStateDictionary(), "sessionPolicy", "user-1", "pat");
        await SiteSettingsAuditTrailDisplayDriver.RecordIfSavedAsync(manager, invalid, "general", "user-1", "pat");

        var saved = Assert.Single(recorded);
        Assert.Equal((SecurityConfigurationAuditTrailEvents.SettingsSaved, "sessionPolicy", "user-1"), (saved.Name, saved.AuditTrailEventItem.Name, saved.UserId));
    }

    private static IAuditTrailManager Manager(List<AuditTrailContext<SecurityConfigurationAuditData>> recorded)
    {
        var manager = new Mock<IAuditTrailManager>();
        manager.Setup(m => m.RecordEventAsync(It.IsAny<AuditTrailContext<SecurityConfigurationAuditData>>()))
            .Callback<AuditTrailContext<SecurityConfigurationAuditData>>(recorded.Add)
            .Returns(Task.CompletedTask);

        return manager.Object;
    }

    private static HttpContextAccessor SignedIn()
        => new() { HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "user-1"), new Claim(ClaimTypes.Name, "pat")], "test")) } };
}
