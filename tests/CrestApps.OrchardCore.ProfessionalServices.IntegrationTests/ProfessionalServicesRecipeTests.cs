using CrestApps.Core.Services;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.Rates.Services;
using CrestApps.OrchardCore.Reports.Designer.Models;
using CrestApps.OrchardCore.ServiceLevels.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Contents;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The Professional Services setup recipe on a fresh tenant: every default a new professional services site starts with.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class ProfessionalServicesRecipeTests
{
    private readonly ProfessionalServicesTestHost _host;

    public ProfessionalServicesRecipeTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task ProfessionalServicesRecipe_FreshTenant_CreatesDefaults()
    {
        // Act
        var tenant = await _host.CreateTenantAsync();

        // Assert
        await _host.InTenantAsync(tenant, async services =>
        {
            var hours = (await services.GetRequiredService<ICatalog<BusinessHoursSchedule>>().GetAllAsync()).Single(schedule => schedule.Name == "Business hours");

            var policies = services.GetRequiredService<IServiceLevelPolicyManager>();

            foreach (var name in new[] { "Gold", "Silver", "Bronze" })
            {
                var policy = await policies.FindByNameAsync(Tickets.TicketsConstants.ServiceLevelScope, name);

                Assert.NotNull(policy);
                Assert.Equal(hours.ItemId, policy.HoursScheduleId);

                // The recipe names the priorities; the policy keeps the tenant's own priority ids.
                var priorities = (await services.GetRequiredService<ICatalog<TicketPriority>>().GetAllAsync()).Select(priority => priority.ItemId).ToHashSet();

                Assert.All(policy.Targets, target => Assert.Contains(target.Priority, priorities));
            }

            var desk = (await services.GetRequiredService<ICatalog<TicketDesk>>().GetAllAsync()).Single(desk => desk.Name == "Service Desk");

            Assert.Equal(hours.ItemId, desk.HoursScheduleId);
            Assert.Equal(9, desk.PriorityMatrix.Count);
            Assert.All(desk.PriorityMatrix, rule => Assert.False(string.IsNullOrEmpty(rule.PriorityId)));
            var definitions = services.GetRequiredService<IContentDefinitionManager>();

            foreach (var type in new[] { "Incident", "ServiceRequest", "Problem" })
            {
                var definition = await definitions.GetTypeDefinitionAsync(type);

                Assert.NotNull(definition);
                Assert.Equal(desk.ItemId, definition.Parts.Single(part => part.PartDefinition.Name == "TicketPart").GetSettings<TicketPartSettings>().DefaultDeskId);
            }

            var stages = (await services.GetRequiredService<ITimeStageManager>().GetAllAsync()).ToList();

            foreach (var name in new[] { "Remote support", "Onsite", "After hours", "Internal" })
            {
                Assert.Contains(stages, stage => stage.Name == name);
            }

            var roles = services.GetRequiredService<IWorkRoleManager>();

            foreach (var code in new[] { "TECH", "SENG", "PM" })
            {
                Assert.NotNull(await roles.FindByCodeAsync(code));
            }

            var card = (await services.GetRequiredService<IRateCardManager>().GetAllAsync()).Single(card => card.Name == "Standard rates");
            var technician = await roles.FindByCodeAsync("TECH");
            var afterHours = stages.Single(stage => stage.Name == "After hours");

            Assert.Equal(RateCardStatus.Active, card.Status);
            Assert.Contains(card.Lines, line => line.WorkRoleId == technician.ItemId && line.Value == 125m);
            Assert.Contains(card.Lines, line => line.TimeStageId == afterHours.ItemId && line.Value == 1.5m);

            var roleManager = services.GetRequiredService<RoleManager<IRole>>();

            foreach (var name in new[] { "Service Desk Agent", "Service Manager", "Dispatcher", "Field Technician", "Project Manager", "Resource Manager", "Account Manager", "Sales", "Finance", "Executive", "Professional Services Administrator", "Security Administrator", "Portal User", "Portal Administrator" })
            {
                Assert.NotNull(await roleManager.FindByNameAsync(name));
            }

            async Task AssertGrantedAsync(string permission, params string[] expected)
            {
                var holders = (await services.GetRequiredService<IRoleService>().GetRolesAsync())
                    .OfType<Role>()
                    .Where(role => role.RoleClaims.Any(claim => claim.ClaimType == Permission.ClaimType && claim.ClaimValue == permission))
                    .Select(role => role.RoleName);

                Assert.Equal(expected.Order(StringComparer.Ordinal), holders.Except(["Administrator"]).Order(StringComparer.Ordinal));
            }

            // The figures of the whole site go to the roles whose own records are the whole site's; a project, resource or
            // account manager, who sees part of it, gets the KPIs of what they see and no trend.
            await AssertGrantedAsync("ViewSiteWideProfessionalServicesTrends", "Service Manager", "Finance", "Executive");
            await AssertGrantedAsync("ManageProfessionalServicesInsights", "Service Manager", "Project Manager", "Resource Manager", "Account Manager", "Finance", "Executive");
            await AssertGrantedAsync("RequestAISuggestions", "Service Desk Agent", "Service Manager", "Dispatcher", "Field Technician", "Project Manager", "Resource Manager", "Account Manager", "Sales", "Finance", "Executive", "Professional Services Administrator");

            // The access review reports, pinned to the menu, owned by the super user and shared with the Security Administrator.
            var designs = (await services.GetRequiredService<ICatalog<ReportDesign>>().GetAllAsync()).ToDictionary(design => design.ItemId);

            foreach (var (id, name) in new[] { ("access-review-users", "User Access Review"), ("access-review-role-permissions", "Role Permissions Review"), ("access-review-memberships", "Membership Review") })
            {
                Assert.True(designs.TryGetValue(id, out var design), $"The recipe added no '{id}' report.");
                Assert.Equal(name, design.DisplayText);
                Assert.True(design.ShowInAdminMenu);
                Assert.False(string.IsNullOrEmpty(design.OwnerId));
                Assert.Equal(["Security Administrator"], design.SharedRoles);
            }
        });
    }

    [Fact]
    public async Task ProfessionalServicesRecipe_RolesThatKeepAccounts_ChangeNoOtherContentType()
    {
        // Arrange: a public page, a securable type of the site beside the account type.
        var tenant = await _host.CreateTenantAsync();

        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IContentDefinitionManager>().AlterTypeDefinitionAsync("Page", type => type
            .WithDisplayName("Page")
            .Creatable()
            .Listable()
            .Draftable()
            .Securable()
            .WithPart("TitlePart")));

        // Act
        var grants = await _host.InTenantAsync(tenant, async services =>
        {
            var authorization = services.GetRequiredService<IAuthorizationService>();
            var contentManager = services.GetRequiredService<IContentManager>();
            var roleManager = services.GetRequiredService<RoleManager<IRole>>();
            var users = services.GetRequiredService<UserManager<IUser>>();
            var principals = services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>();
            var grants = new List<string>();

            foreach (var role in roleManager.Roles.Select(role => role.RoleName).Where(name => name != OrchardCoreConstants.Roles.Administrator).ToList())
            {
                // A member of the role as they sign in: the principal carries what the role grants.
                var member = new User
                {
                    UserName = "member-" + role.Replace(' ', '-'),
                    Email = $"member-{role.Replace(' ', '-')}@example.com",
                    EmailConfirmed = true,
                    RoleNames = [role],
                };
                Assert.True((await users.CreateAsync(member, TestSiteLogin.Password)).Succeeded);
                var user = await principals.CreateAsync(member);

                foreach (var type in new[] { "Account", "Page" })
                {
                    // Their own item too: an own-content permission must not reach a page either.
                    foreach (var (whose, owner) in new[] { ("their own", member.UserId), ("another", "someone-else") })
                    {
                        var item = await contentManager.NewAsync(type);
                        item.Owner = owner;

                        foreach (var permission in new[] { CommonPermissions.EditContent, CommonPermissions.PublishContent, CommonPermissions.DeleteContent })
                        {
                            if (await authorization.AuthorizeAsync(user, permission, item))
                            {
                                grants.Add($"{role}: {permission.Name} on {whose} {type}");
                            }
                        }
                    }
                }
            }

            return grants;
        });

        // Assert: Sales and Account Manager edit and publish accounts; no role of the recipe publishes a page.
        Assert.Equal(
        [
            "Account Manager: EditContent on another Account",
            "Account Manager: EditContent on their own Account",
            "Account Manager: PublishContent on another Account",
            "Account Manager: PublishContent on their own Account",
            "Sales: EditContent on another Account",
            "Sales: EditContent on their own Account",
            "Sales: PublishContent on another Account",
            "Sales: PublishContent on their own Account",
        ], grants.Order(StringComparer.Ordinal));
    }
}
