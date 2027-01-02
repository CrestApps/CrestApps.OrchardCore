using System.Net;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Quotes;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Lists.Models;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Agreements.IntegrationTests;

/// <summary>
/// Opportunities and their quotes on a real tenant: Create Quote makes a draft estimate for
/// the opportunity's account that points at the opportunity, and the opportunity shows the one-time and monthly
/// recurring amounts of its primary quote.
/// </summary>
[Collection(AgreementsCollection.Name)]
public sealed class OpportunityQuoteTests
{
    // The opportunity content type the test defines.
    private const string OpportunityType = "SalesOpportunity";

    private readonly AgreementsTestHost _host;

    public OpportunityQuoteTests(AgreementsTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task CreateQuote_LinksBoth()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(InvoicingConstants.Features.Estimates, OmnichannelConstants.Features.Crm);
        var opportunityId = await CreateOpportunityAsync(_host, tenant, "acc-quote");

        // Act: Create Quote, then lines worked out and saved on the draft.
        var quoteId = await _host.InTenantAsync(tenant, async services =>
        {
            var opportunity = await services.GetRequiredService<IContentManager>().GetAsync(opportunityId, VersionOptions.Latest);

            return (await services.GetRequiredService<OpportunityQuoteService>().CreateQuoteAsync(opportunity, TestContext.Current.CancellationToken)).ItemId;
        });
        await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var quote = await manager.FindByIdAsync(quoteId, TestContext.Current.CancellationToken);

            quote.Currency = "USD";
            quote.Lines =
            [
                new DocumentLine { Id = "fw", Kind = DocumentLineKind.Item, Name = "Firewall", Quantity = 1m, UnitPrice = 900m },
                new DocumentLine { Id = "ws", Kind = DocumentLineKind.Recurring, Name = "Workstation support", Quantity = 10m, UnitPrice = 75m, EstimateOptions = new EstimateLineOptions { Recurrence = new EstimateRecurrence() } },
            ];

            await EstimateCalculation.ApplyAsync(services.GetRequiredService<IDocumentCalculator>(), [], quote, await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>(), null, TestContext.Current.CancellationToken);
            await manager.UpdateAsync(quote, cancellationToken: TestContext.Current.CancellationToken);
        });

        var (estimate, part, quotes) = await _host.InTenantAsync(tenant, async services =>
        {
            var quote = await services.GetRequiredService<IEstimateManager>().FindByIdAsync(quoteId, TestContext.Current.CancellationToken);
            var opportunity = await services.GetRequiredService<IContentManager>().GetAsync(opportunityId, VersionOptions.Latest);
            var list = await services.GetRequiredService<OpportunityQuoteService>().ListQuotesAsync(opportunityId, TestContext.Current.CancellationToken);

            return (quote, opportunity.Get<OpportunityPart>(nameof(OpportunityPart)), list);
        });

        // Assert: the quote points at the opportunity and its account; the opportunity at its quote and its amounts.
        Assert.Equal((opportunityId, new PartyRef(PartyKinds.Account, "acc-quote"), "Acme expansion"), (estimate.OpportunityId, estimate.BillTo.Party, estimate.Reference));
        Assert.Equal(quoteId, Assert.Single(quotes).ItemId);
        Assert.Equal((quoteId, 900m, 750m, "USD"), (part.PrimaryQuoteId, part.OneTimeAmount, part.RecurringAmount, part.QuoteCurrency));
    }

    [Fact]
    public async Task TheOpportunityOfAnEstimate_IsNotChosenByWhoeverPostsItsEditor()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(InvoicingConstants.Features.Estimates, OmnichannelConstants.Features.Crm);
        var opportunityId = await CreateOpportunityAsync(_host, tenant, "acc-quote");
        using var admin = await _host.CreateAdminClientAsync(tenant);
        var estimateId = await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var estimate = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            estimate.Currency = "USD";
            estimate.Lines = [new DocumentLine { Id = "fw", Name = "Firewall", Quantity = 1m, UnitPrice = 900m }];
            await manager.CreateAsync(estimate, TestContext.Current.CancellationToken);

            return estimate.ItemId;
        });
        var path = $"Admin/estimates/Edit/{estimateId}";
        var page = (await admin.GetStringAsync(path, TestContext.Current.CancellationToken)).Replace("<form method=\"post\" class=\"no-multisubmit\">", $"<form method=\"post\" action=\"{path}\">", StringComparison.Ordinal);
        var (action, fields) = TestForm.Read(page, "/estimates/edit/");

        // Act
        using var content = new FormUrlEncodedContent([.. fields, new("Estimate.OpportunityId", opportunityId), new("OpportunityId", opportunityId)]);
        using var response = await admin.PostAsync($"{action}?opportunityId={opportunityId}", content, TestContext.Current.CancellationToken);
        var (estimate, part) = await ReadAsync(tenant, estimateId, opportunityId, VersionOptions.Published);

        // Assert
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Null(estimate.OpportunityId);
        Assert.Null(part.OneTimeAmount);
    }

    [Fact]
    public async Task ADraftOfAnOpportunity_StaysAsItIs_AndGetsTheAmountsOncePublished()
    {
        // Arrange: a draft with a title of its own.
        var tenant = await _host.CreateTenantAsync(InvoicingConstants.Features.Estimates, OmnichannelConstants.Features.Crm);
        var opportunityId = await CreateOpportunityAsync(_host, tenant, "acc-quote");
        await _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var draft = await contentManager.GetAsync(opportunityId, VersionOptions.DraftRequired);
            draft.DisplayText = "Not said yet";
            await contentManager.UpdateAsync(draft);
        });

        // Act
        var quoteId = await _host.InTenantAsync(tenant, async services =>
        {
            var opportunity = await services.GetRequiredService<IContentManager>().GetAsync(opportunityId, VersionOptions.Published);
            var quote = await services.GetRequiredService<OpportunityQuoteService>().CreateQuoteAsync(opportunity, TestContext.Current.CancellationToken);

            return quote.ItemId;
        });
        await PriceAsync(tenant, quoteId, 900m);
        var (_, published) = await ReadAsync(tenant, quoteId, opportunityId, VersionOptions.Published);
        var (draftText, draftPart, isPublished) = await _host.InTenantAsync(tenant, async services =>
        {
            var draft = await services.GetRequiredService<IContentManager>().GetAsync(opportunityId, VersionOptions.Draft);

            return (draft?.DisplayText, draft?.Get<OpportunityPart>(nameof(OpportunityPart)), draft?.Published);
        });
        await _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            await contentManager.PublishAsync(await contentManager.GetAsync(opportunityId, VersionOptions.DraftRequired));
        });
        var (_, after) = await ReadAsync(tenant, quoteId, opportunityId, VersionOptions.Published);

        // Assert
        Assert.Equal(900m, published.OneTimeAmount);
        Assert.Equal(("Not said yet", null, false), (draftText, draftPart.OneTimeAmount, isPublished));
        Assert.Equal((quoteId, 900m), (after.PrimaryQuoteId, after.OneTimeAmount));
    }

    [Fact]
    public async Task QuoteAmounts_AreShownOnlyToWhomMaySeeEstimates()
    {
        // Arrange: someone who edits every opportunity, and may not see invoices or estimates.
        var tenant = await _host.CreateTenantAsync(InvoicingConstants.Features.Estimates, OmnichannelConstants.Features.Crm);
        var opportunityId = await CreateOpportunityAsync(_host, tenant, "acc-quote");
        var quoteId = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<OpportunityQuoteService>()
            .CreateQuoteAsync(await services.GetRequiredService<IContentManager>().GetAsync(opportunityId, VersionOptions.Published), TestContext.Current.CancellationToken)).ItemId);
        await PriceAsync(tenant, quoteId, 1234.56m);
        await _host.InTenantAsync(tenant, async services =>
        {
            var role = new Role { RoleName = "Seller" };

            foreach (var name in new[] { "AccessAdminPanel", "EditContent", "ViewContent", "ListContent" })
            {
                role.RoleClaims.Add(new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = name });
            }

            Assert.True((await services.GetRequiredService<RoleManager<IRole>>().CreateAsync(role)).Succeeded);
        });
        await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateUserAsync(services, "seller", "Seller"));
        using var seller = await _host.Host.CreateClientAsync(tenant.BaseAddress, "seller", cancellationToken: TestContext.Current.CancellationToken);
        using var admin = await _host.CreateAdminClientAsync(tenant);
        (string Path, string Marker)[] pages =
        [
            ($"Admin/Contents/ContentItems/{OpportunityType}", "Acme expansion"),
            ($"Admin/Contents/ContentItems/{opportunityId}/Edit", "Where the deal is in the pipeline."),
        ];

        foreach (var (path, marker) in pages)
        {
            // Act
            var shown = await admin.GetStringAsync(path, TestContext.Current.CancellationToken);
            var hidden = await seller.GetStringAsync(path, TestContext.Current.CancellationToken);

            // Assert
            Assert.Contains("1,234.56", shown, StringComparison.Ordinal);
            Assert.Contains(marker, hidden, StringComparison.Ordinal);
            Assert.DoesNotContain("1,234.56", hidden, StringComparison.Ordinal);
            Assert.DoesNotContain("1234.56", hidden, StringComparison.Ordinal);
        }
    }

    private Task PriceAsync(TestTenant tenant, string quoteId, decimal price)
        => _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var quote = await manager.FindByIdAsync(quoteId, TestContext.Current.CancellationToken);

            quote.Currency = "USD";
            quote.Lines = [new DocumentLine { Id = "fw", Name = "Firewall", Quantity = 1m, UnitPrice = price }];

            await EstimateCalculation.ApplyAsync(services.GetRequiredService<IDocumentCalculator>(), [], quote, await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>(), null, TestContext.Current.CancellationToken);
            await manager.UpdateAsync(quote, cancellationToken: TestContext.Current.CancellationToken);
        });

    private Task<(Estimate Estimate, OpportunityPart Part)> ReadAsync(TestTenant tenant, string estimateId, string opportunityId, VersionOptions version)
        => _host.InTenantAsync(tenant, async services => (
            await services.GetRequiredService<IEstimateManager>().FindByIdAsync(estimateId, TestContext.Current.CancellationToken),
            (await services.GetRequiredService<IContentManager>().GetAsync(opportunityId, version)).Get<OpportunityPart>(nameof(OpportunityPart))));

    // Defines the opportunity content type when needed and creates a published opportunity in an account.
    internal static async Task<string> CreateOpportunityAsync(AgreementsTestHost host, TestTenant tenant, string accountId)
    {
        await host.InTenantAsync(tenant, async services =>
        {
            var definitions = services.GetRequiredService<IContentDefinitionManager>();

            if (await definitions.GetTypeDefinitionAsync(OpportunityType) is null)
            {
                await definitions.AlterTypeDefinitionAsync(OpportunityType, type => type
                    .WithPart(OmnichannelConstants.ContentParts.Opportunity)
                    .Creatable()
                    .Listable()
                    .Draftable()
                    .Versionable());
            }
        });

        return await host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var opportunity = await contentManager.NewAsync(OpportunityType);

            opportunity.DisplayText = "Acme expansion";
            opportunity.Alter<ContainedPart>(contained => contained.ListContentItemId = accountId);

            await contentManager.CreateAsync(opportunity, VersionOptions.Published);

            return opportunity.ContentItemId;
        });
    }
}
