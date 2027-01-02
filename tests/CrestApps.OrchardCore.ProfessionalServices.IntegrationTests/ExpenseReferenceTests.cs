using System.Net;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Projects;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Contents;
using OrchardCore.Security;
using OrchardCore.Title.Models;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// The customer, agreement and project an expense is charged to, posted to the report's page over HTTP: only records the
/// person may view are taken, only an account is a customer, and a refused id gives nothing about its record away.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class ExpenseReferenceTests
{
    private const string NoteType = "InternalNote";
    private const string NoteTitle = "Acquisition of Fabrikam";
    private const string AccountName = "Contoso Harbor";
    private const string AgreementName = "Contoso managed services";
    private const string ProjectName = "Contoso office move";

    private readonly ProfessionalServicesTestHost _host;

    public ExpenseReferenceTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task PostedReference_IsTakenOnlyWhenThePersonMayViewIt()
    {
        // Arrange: a customer with an agreement and a project, and a content item that is no customer.
        var tenant = await _host.CreateTenantAsync(ExpensesConstants.Features.Expenses, AgreementsConstants.Features.Agreements, ProjectsConstants.Features.Projects);
        await _host.AllowPasswordOnlyAsync(tenant);
        var records = await RecordsAsync(tenant);

        // A Service Desk Agent views content, and no agreement or project; a Field Technician views none of them, once
        // the site no longer lets every signed-in person view content.
        await CloseContentAsync(tenant);
        var agent = await _host.UserAsync(tenant, "refs-agent", "Service Desk Agent");
        var technician = await _host.UserAsync(tenant, "refs-technician", "Field Technician");
        var agentReport = await _host.DraftReportAsync(tenant, agent);
        var technicianReport = await _host.DraftReportAsync(tenant, technician);
        using var asAgent = await _host.CreateClientAsync(tenant, agent.UserName);
        using var asTechnician = await _host.CreateClientAsync(tenant, technician.UserName);

        // Act and assert: each record the person can't view is refused, unnamed and unsaved.
        await RefusedAsync(asAgent, agentReport, "NewItem.AccountId", records.NoteId, NoteTitle);
        await RefusedAsync(asAgent, agentReport, "NewItem.AgreementId", records.AgreementId, AgreementName);
        await RefusedAsync(asAgent, agentReport, "NewItem.ProjectId", records.ProjectId, ProjectName);
        await RefusedAsync(asTechnician, technicianReport, "NewItem.AccountId", records.AccountId, AccountName);

        // The customer the agent may view is taken, and named on the page.
        var (status, _, _) = await SaveAsync(asAgent, agentReport, "NewItem.AccountId", records.AccountId);
        Assert.Equal(HttpStatusCode.Found, status);

        var saved = Assert.Single((await _host.ReportAsync(tenant, agentReport)).Items, item => item.AccountId is not null);
        var (_, html) = await GetAsync(asAgent, $"Admin/expenses/report/{agentReport}");
        Assert.Equal(records.AccountId, saved.AccountId);
        Assert.Contains(AccountName, html, StringComparison.Ordinal);

        async Task RefusedAsync(HttpClient session, string reportId, string field, string id, string title)
        {
            var (answer, body, _) = await SaveAsync(session, reportId, field, id);
            var (_, page) = await GetAsync(session, $"Admin/expenses/report/{reportId}");

            Assert.True(answer == HttpStatusCode.OK, $"{field} {title}: answered {answer}.");
            Assert.DoesNotContain(title, body, StringComparison.Ordinal);
            Assert.DoesNotContain(title, page, StringComparison.Ordinal);
            Assert.Contains("validation-summary-errors", body, StringComparison.Ordinal);
            Assert.Single((await _host.ReportAsync(tenant, reportId)).Items);
        }
    }

    // Fills the page's own form as a browser posts it, with one reference typed in.
    private static async Task<(HttpStatusCode Status, string Html, string Location)> SaveAsync(HttpClient session, string reportId, string field, string id)
    {
        var (status, html) = await GetAsync(session, $"Admin/expenses/report/{reportId}");
        Assert.Equal(HttpStatusCode.OK, status);

        var (action, fields) = TestForm.Read(html, "/item");
        var category = System.Text.RegularExpressions.Regex.Match(html, "<option value=\"(?<id>[^\"]+)\"[^>]*>Travel</option>").Groups["id"].Value;
        var posted = new Dictionary<string, string>
        {
            ["NewItem.Date"] = "2026-11-17",
            ["NewItem.CategoryId"] = category,
            ["NewItem.Description"] = "Train",
            ["NewItem.Amount"] = "12",
            ["NewItem.Currency"] = "USD",
            ["NewItem.Billable"] = "true",
            [field] = id,
        };

        using var content = new FormUrlEncodedContent([.. fields.Where(pair => !posted.ContainsKey(pair.Key)), .. posted]);
        using var response = await session.PostAsync(action, content, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), response.Headers.Location?.ToString());
    }

    private static async Task<(HttpStatusCode Status, string Html)> GetAsync(HttpClient session, string path)
    {
        using var response = await session.GetAsync(path, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    // Takes View content from the roles everyone has, so only a person's own roles give it.
    private Task CloseContentAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var roles = services.GetRequiredService<RoleManager<IRole>>();

            foreach (var name in new[] { OrchardCoreConstants.Roles.Anonymous, OrchardCoreConstants.Roles.Authenticated })
            {
                var role = (Role)await roles.FindByNameAsync(name);

                role.RoleClaims.RemoveAll(claim => claim.ClaimValue == CommonPermissions.ViewContent.Name);
                Assert.True((await roles.UpdateAsync(role)).Succeeded);
            }
        });

    private Task<(string AccountId, string AgreementId, string ProjectId, string NoteId)> RecordsAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var token = TestContext.Current.CancellationToken;

            await services.GetRequiredService<IContentDefinitionManager>().AlterTypeDefinitionAsync(NoteType, type => type.Creatable().Listable().WithPart("TitlePart"));

            var accountId = await ContentAsync(services, "Account", AccountName);
            var noteId = await ContentAsync(services, NoteType, NoteTitle);

            var agreements = services.GetRequiredService<IAgreementManager>();
            var agreement = await agreements.NewAsync(cancellationToken: token);
            agreement.Name = AgreementName;
            agreement.AccountId = accountId;
            agreement.Kind = AgreementKinds.TimeAndMaterials;
            agreement.Currency = "USD";
            agreement.Status = AgreementStatus.Active;
            agreement.TimeZoneId = "UTC";
            agreement.StartDate = new DateOnly(2026, 1, 1);
            await agreements.CreateAsync(agreement, token);

            var project = await services.GetRequiredService<ICatalogManager<Project>>().NewAsync(cancellationToken: token);
            project.Name = ProjectName;
            project.AccountId = accountId;
            project.Currency = "USD";
            project.StartDate = new DateOnly(2026, 11, 1);
            var created = await services.GetRequiredService<IProjectService>().CreateAsync(project, token);
            Assert.True(created.Succeeded, string.Join(" ", created.Errors));

            return (accountId, agreement.ItemId, created.Value.ItemId, noteId);
        });

    private static async Task<string> ContentAsync(IServiceProvider services, string type, string title)
    {
        var contentManager = services.GetRequiredService<IContentManager>();
        var item = await contentManager.NewAsync(type);

        item.DisplayText = title;
        item.Alter<TitlePart>("TitlePart", part => part.Title = title);
        await contentManager.CreateAsync(item, VersionOptions.Published);

        return item.ContentItemId;
    }
}
