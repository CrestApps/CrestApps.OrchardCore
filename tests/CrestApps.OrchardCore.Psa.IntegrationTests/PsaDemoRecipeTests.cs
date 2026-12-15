using System.Net;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Environment.Shell;
using YesSql;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// The PSA demo recipe (WP16-T09): a fresh trial tenant set up from it has the PSA setup and its sample records, and its
/// main pages open.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class PsaDemoRecipeTests
{
    private const string DemoRecipeName = "PsaDemo";

    private readonly PsaTestHost _host;

    public PsaDemoRecipeTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task DemoTenant_HasSampleRecordsAndMainPagesOpen()
    {
        // Arrange: a fresh tenant from the demo recipe; the session policy is turned off so a cookie signs in.
        var tenant = await _host.CreateTenantFromRecipeAsync(DemoRecipeName);

        await _host.InTenantAsync(tenant, async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();
            var sessionPolicy = (await features.GetEnabledFeaturesAsync()).Where(feature => feature.Id == UsersConstants.Feature.SessionPolicy).ToList();

            if (sessionPolicy.Count > 0)
            {
                await features.DisableFeaturesAsync(sessionPolicy, force: true);
            }
        });

        // Act
        var counts = await _host.InTenantAsync(tenant, async services =>
        {
            var session = services.GetRequiredService<ISession>();
            var cancellationToken = TestContext.Current.CancellationToken;
            var tickets = await session.Query<ContentItem, ContentItemIndex>(index => index.Latest && (index.ContentType == "Incident" || index.ContentType == "ServiceRequest")).ListAsync(cancellationToken);
            var entries = await services.GetRequiredService<ITimeTrackerService>().ListAsync(new TimeEntryQuery { FromUtc = DateTime.UtcNow.AddDays(-30), ToUtc = DateTime.UtcNow.AddDays(1) });

            return new Dictionary<string, int>
            {
                ["accounts"] = await session.QueryIndex<ContentItemIndex>(index => index.ContentType == "Account" && index.Published).CountAsync(cancellationToken),
                ["contacts"] = await session.QueryIndex<ContentItemIndex>(index => index.ContentType == "Contact" && index.Published).CountAsync(cancellationToken),
                ["active agreements"] = (await services.GetRequiredService<ICatalog<Agreement>>().GetAllAsync(cancellationToken)).Count(agreement => agreement.Status == AgreementStatus.Active),
                ["numbered tickets"] = tickets.Count(ticket => ticket.TryGet<TicketPart>(out var part) && !string.IsNullOrEmpty(part.Number) && !string.IsNullOrEmpty(part.StatusId)),
                ["projects"] = (await services.GetRequiredService<ProjectStore>().GetAllAsync(cancellationToken)).Count,
                ["tasks"] = (await services.GetRequiredService<ProjectTaskStore>().GetAllAsync(cancellationToken)).Count,
                ["time entries"] = entries.Count,
                ["invoices"] = (await services.GetRequiredService<IInvoiceStore>().GetAllAsync(cancellationToken)).Count,
            };
        });

        var pages = new Dictionary<string, HttpStatusCode>();

        foreach (var path in new[]
        {
            "Admin",
            "Admin/tickets",
            "Admin/Contents/ContentItems/Account",
            "Admin/assets",
            "Admin/agreements",
            "Admin/projects",
            "Admin/time/my",
            "Admin/invoices",
            "Admin/psa/get-started",
        })
        {
            pages[path] = await PsaAdminPages.GetAsync(_host, tenant, path);
        }

        // Assert
        Assert.Equal(
            new Dictionary<string, int>
            {
                ["accounts"] = 4,
                ["contacts"] = 6,
                ["active agreements"] = 3,
                ["numbered tickets"] = 6,
                ["projects"] = 2,
                ["tasks"] = 5,
                ["time entries"] = 5,
                ["invoices"] = 2,
            },
            counts);
        Assert.Empty(pages.Where(page => page.Value != HttpStatusCode.OK).Select(page => $"{page.Key}: {page.Value}"));
    }
}
