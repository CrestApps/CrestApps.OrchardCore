using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Quotes;
using CrestApps.OrchardCore.Parties.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Lists.Models;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// Opportunities and their quotes on a real tenant (WP07-T05, plan M04 item 4): Create Quote makes a draft estimate for
/// the opportunity's account that points at the opportunity, and the opportunity shows the one-time and monthly
/// recurring amounts of its primary quote.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class OpportunityQuoteTests
{
    /// <summary>
    /// The opportunity content type the tests define.
    /// </summary>
    internal const string OpportunityType = "SalesOpportunity";

    private readonly PsaTestHost _host;

    public OpportunityQuoteTests(PsaTestHost host)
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

            await EstimateCalculation.ApplyAsync(services.GetRequiredService<IDocumentCalculator>(), [], quote, await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>(), issueDate: null, TestContext.Current.CancellationToken);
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

    /// <summary>
    /// Defines the opportunity content type when needed and creates a published opportunity in an account.
    /// </summary>
    internal static async Task<string> CreateOpportunityAsync(PsaTestHost host, PsaTenant tenant, string accountId)
    {
        await host.InTenantAsync(tenant, async services =>
        {
            var definitions = services.GetRequiredService<IContentDefinitionManager>();

            if (await definitions.GetTypeDefinitionAsync(OpportunityType) is null)
            {
                await definitions.AlterTypeDefinitionAsync(OpportunityType, type => type
                    .WithPart(OmnichannelConstants.ContentParts.Opportunity)
                    .Creatable()
                    .Listable());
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
