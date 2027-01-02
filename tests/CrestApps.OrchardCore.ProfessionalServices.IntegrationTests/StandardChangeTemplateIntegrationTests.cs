using System.Net;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Changes.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Environment.Shell;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Security.Services;
using OrchardCore.Title.Models;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;
using YesSql;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The second person of a standard change template on a real site: what a created, imported or updated content item
/// says about its template is not believed, an approval the site holds outlives a request, and the page that makes a
/// template of an approved change refuses who may not manage changes.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class StandardChangeTemplateIntegrationTests
{
    private const string Plan = "Restart the print spooler.";

    private readonly ProfessionalServicesTestHost _host;

    public StandardChangeTemplateIntegrationTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task ATemplate_IsOnlyOneWithAnApprovalTheSiteGave()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(TicketsCmdbConstants.Features.Changes);

        // Act: a change created by code, and one imported, that say they are approved templates.
        var createdId = await _host.InTenantAsync(tenant, services => CreateAsync(services, Forged(Plan)));
        var importedId = await _host.InTenantAsync(tenant, async services =>
        {
            var item = await services.GetRequiredService<IContentManager>().NewAsync(TicketsCmdbConstants.Changes.ContentType);

            item.Alter<TitlePart>(title => title.Title = "Imported");
            item.ContentItemVersionId = item.ContentItemId + "v";
            item.Latest = item.Published = true;
            item.Apply(Forged(Plan));

            await services.GetRequiredService<IContentManager>().ImportAsync([item]);

            return item.ContentItemId;
        });

        // Assert
        Assert.False((await PartAsync(tenant, createdId)).IsTemplate);
        Assert.Null((await PartAsync(tenant, createdId)).TemplateApproval);
        Assert.False((await PartAsync(tenant, importedId)).IsTemplate);

        // Act: a later update says it again.
        await SaveAsync(tenant, createdId, part =>
        {
            part.IsTemplate = true;
            part.TemplateApproval = Forged(Plan).TemplateApproval;
            part.PlanWriterIds = ["someone"];
        });

        // Assert: and its writer stays unknown.
        Assert.False((await PartAsync(tenant, createdId)).IsTemplate);
        Assert.Equal([string.Empty], (await PartAsync(tenant, createdId)).PlanWriterIds);

        // Act: the site approves it, as the editor and 'Make template' do.
        await ApproveAsync(tenant, createdId);

        // Assert: it is one in later requests, after a save that leaves the plan alone, and no longer after one that doesn't.
        Assert.True(ChangePlan.IsApprovedTemplate(await PartAsync(tenant, createdId)));
        await SaveAsync(tenant, createdId, part => part.PlannedStartUtc = DateTime.UtcNow);
        Assert.True(ChangePlan.IsApprovedTemplate(await PartAsync(tenant, createdId)));
        await ImportPlanAsync(tenant, createdId, "Replace the core switch.");
        Assert.Equal("Replace the core switch.", (await PartAsync(tenant, createdId)).ImplementationPlan);
        Assert.False((await PartAsync(tenant, createdId)).IsTemplate);
    }

    [Fact]
    public async Task ATicketReadByAQuery_IsComparedWithWhatIsStored()
    {
        // Arrange: an approved template.
        var tenant = await _host.CreateTenantAsync(TicketsCmdbConstants.Features.Changes);
        var id = await _host.InTenantAsync(tenant, services => CreateAsync(services, new ChangePart { Type = ChangeType.Standard, ImplementationPlan = Plan }));

        await ApproveAsync(tenant, id);

        // Act: code that reads it with its own query saves it with the plan it has.
        await SaveQueriedAsync(tenant, id, part => part.PlannedStartUtc = DateTime.UtcNow);

        // Assert
        Assert.True(ChangePlan.IsApprovedTemplate(await PartAsync(tenant, id)));

        // Act: and with another plan, which it says was approved.
        await SaveQueriedAsync(tenant, id, part =>
        {
            part.ImplementationPlan = "Replace the core switch.";
            part.TemplateApproval = Forged(part.ImplementationPlan).TemplateApproval;
        });

        // Assert
        Assert.Equal("Replace the core switch.", (await PartAsync(tenant, id)).ImplementationPlan);
        Assert.False((await PartAsync(tenant, id)).IsTemplate);
    }

    [Fact]
    public async Task MakeTemplate_NeedsManageChanges_AndAnApprovedChange()
    {
        // Arrange: a change nobody approved, and two people who see it; only one manages changes.
        var tenant = await _host.CreateTenantAsync(TicketsCmdbConstants.Features.Changes);

        await PrepareSignInAsync(tenant);

        var changeId = await _host.InTenantAsync(tenant, services => CreateAsync(services, new ChangePart
        {
            State = ChangeState.Approved,
            ApprovalOutcome = ChangeApprovalOutcome.Approved,
            ApprovalRequestId = "made-up",
            ImplementationPlan = Plan,
        }));

        // Act
        var viewer = await PostAsync("viewer");
        var manager = await PostAsync("manager");

        // Assert: one is refused by permission, the other because the change only says it was approved.
        Assert.False(viewer.ReachedTheAction, $"{viewer.Status} {viewer.Location}");
        Assert.True(manager.ReachedTheAction, $"{manager.Status} {manager.Location}");
        Assert.EndsWith(changeId, manager.Location, StringComparison.OrdinalIgnoreCase);
        Assert.False((await PartAsync(tenant, changeId)).IsTemplate);

        async Task<(HttpStatusCode Status, string Location, bool ReachedTheAction)> PostAsync(string userName)
        {
            using var client = await _host.CreateClientAsync(tenant, userName);
            using var page = await client.GetAsync("Admin/ticket/" + changeId, TestContext.Current.CancellationToken);

            Assert.True(page.StatusCode == HttpStatusCode.OK, $"{userName}: {page.StatusCode}");

            using var content = new FormUrlEncodedContent(
            [
                KeyValuePair.Create("__RequestVerificationToken", OrchardTestHost.AntiforgeryToken(await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken))),
            ]);
            using var response = await client.PostAsync($"Admin/ticket/{changeId}/change/template", content, TestContext.Current.CancellationToken);
            var status = response.StatusCode;
            var location = response.Headers.Location?.ToString();

            return (status, location, status == HttpStatusCode.Redirect && location?.Contains("/ticket/", StringComparison.OrdinalIgnoreCase) == true && !location.Contains("ReturnUrl", StringComparison.OrdinalIgnoreCase));
        }
    }

    private static ChangePart Forged(string plan)
    {
        var part = new ChangePart { Type = ChangeType.Standard, IsTemplate = true, ImplementationPlan = plan };

        part.TemplateApproval = new ChangeTemplateApproval { PlanVersion = ChangePlan.VersionOf(part), ApprovedById = "nobody" };

        return part;
    }

    private static async Task<string> CreateAsync(IServiceProvider services, ChangePart part)
    {
        var item = await services.GetRequiredService<IContentManager>().NewAsync(TicketsCmdbConstants.Changes.ContentType);
        var desk = (await services.GetRequiredService<CrestApps.Core.Services.ICatalog<TicketDesk>>().GetAllAsync()).First();

        item.Apply(part);

        var created = await services.GetRequiredService<ITicketService>().CreateAsync(new TicketCreateRequest
        {
            Ticket = item,
            ContentType = TicketsCmdbConstants.Changes.ContentType,
            Subject = "Restart the print server",
            Body = "It hangs once a month.",
            DeskId = desk.ItemId,
            Channel = TicketsConstants.Channels.Agent,
        });

        Assert.True(created.Succeeded, string.Join(" ", created.Errors));

        return created.Ticket.ContentItemId;
    }

    private Task<ChangePart> PartAsync(TestTenant tenant, string id)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IContentManager>().GetAsync(id, VersionOptions.Latest)).GetOrCreate<ChangePart>());

    private Task SaveAsync(TestTenant tenant, string id, Action<ChangePart> change)
        => _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IContentManager>();
            var item = await manager.GetAsync(id, VersionOptions.Latest);

            item.Alter(change);
            await manager.UpdateAsync(item);
        });

    // The site's own approval, as the editor and 'Make template' give it.
    private Task ApproveAsync(TestTenant tenant, string id)
        => _host.InTenantAsync(tenant, async services =>
        {
            var plans = services.GetRequiredService<ChangePlanTracker>();
            var edited = await services.GetRequiredService<ITicketService>().EditAsync(id, item =>
            {
                item.Alter<ChangePart>(part => plans.Approve(id, part, new ChangeTemplateApproval { ApprovedById = "approver", ApprovedUtc = DateTime.UtcNow }));

                return Task.FromResult(true);
            });

            Assert.True(edited.Succeeded, string.Join(" ", edited.Errors));
        });

    // Saves a ticket read with a query, which the content manager never loaded.
    private Task SaveQueriedAsync(TestTenant tenant, string id, Action<ChangePart> change)
        => _host.InTenantAsync(tenant, async services =>
        {
            var item = await services.GetRequiredService<ISession>()
                .Query<ContentItem, ContentItemIndex>(index => index.ContentItemId == id && index.Latest)
                .FirstOrDefaultAsync();

            item.Alter(change);
            await services.GetRequiredService<IContentManager>().UpdateAsync(item);
        });

    // Imports the stored version of a ticket with another plan, as a deployment plan of a changed copy does.
    private Task ImportPlanAsync(TestTenant tenant, string id, string plan)
        => _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IContentManager>();
            var json = JObject.FromObject(await manager.GetAsync(id, VersionOptions.Latest));

            json[nameof(ChangePart)][nameof(ChangePart.ImplementationPlan)] = plan;
            await manager.ImportAsync([json.ToObject<ContentItem>()]);
        });

    // The pages are asked for with a password-only cookie, by people whose roles this test made.
    private Task PrepareSignInAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();
            var sessionPolicy = (await features.GetEnabledFeaturesAsync()).Where(feature => feature.Id == UsersConstants.Feature.SessionPolicy).ToList();

            if (sessionPolicy.Count > 0)
            {
                await features.DisableFeaturesAsync(sessionPolicy, force: true);
            }

            await CreateUserAsync(services, "viewer", TicketsPermissions.ViewAllTickets, TicketsPermissions.EditTickets, TicketsChangesPermissions.ViewChanges);
            await CreateUserAsync(services, "manager", TicketsPermissions.ViewAllTickets, TicketsPermissions.EditTickets, TicketsChangesPermissions.ManageChanges);
        });

    private static async Task CreateUserAsync(IServiceProvider services, string userName, params Permission[] permissions)
    {
        var role = new Role { RoleName = "Role of " + userName };

        role.RoleClaims.Add(new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = "AccessAdminPanel" });
        role.RoleClaims.AddRange(permissions.Select(permission => new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = permission.Name }));
        await services.GetRequiredService<RoleManager<IRole>>().CreateAsync(role);

        var errors = new List<string>();

        await services.GetRequiredService<IUserService>().CreateUserAsync(
            new User { UserName = userName, Email = userName + "@example.com", EmailConfirmed = true, IsEnabled = true, RoleNames = [role.RoleName] },
            TestSiteLogin.Password,
            (_, message) => errors.Add(message));

        Assert.Empty(errors);
    }
}
