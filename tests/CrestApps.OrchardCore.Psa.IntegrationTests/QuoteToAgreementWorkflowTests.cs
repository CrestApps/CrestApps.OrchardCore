using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Quotes;
using CrestApps.OrchardCore.Signatures.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// Workflow W1 to the agreement on a real tenant (WP07-T06, plan section 15.2): a quote is created from an opportunity,
/// its low margin needs approval, it is approved and sent, the customer chooses an option and signs, and accepting turns
/// its recurring section into one draft agreement; the opportunity shows the accepted quote's amounts.
/// </summary>
[Collection(PsaCollection.Name)]
public sealed class QuoteToAgreementWorkflowTests
{
    private readonly PsaTestHost _host;

    public QuoteToAgreementWorkflowTests(PsaTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task W1_OpportunityToAgreement()
    {
        // Arrange: margins below 30% need approval; an opportunity in the account acc-w1.
        var tenant = await _host.CreateTenantAsync(InvoicingConstants.Features.Estimates, OmnichannelConstants.Features.Crm, AgreementInvoicingConstants.Features.Area);
        await _host.InTenantAsync(tenant, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.Put(new EstimateApprovalSettings { MinimumMarginPercent = 30m });
            await siteService.UpdateSiteSettingsAsync(site);
        });
        var opportunityId = await OpportunityQuoteTests.CreateOpportunityAsync(_host, tenant, "acc-w1");

        // Act 1: Create Quote, then the quote's lines: hardware at a thin margin, an option, and managed services.
        var quoteId = await _host.InTenantAsync(tenant, async services =>
        {
            var opportunity = await services.GetRequiredService<IContentManager>().GetAsync(opportunityId, VersionOptions.Latest);
            var quote = await services.GetRequiredService<OpportunityQuoteService>().CreateQuoteAsync(opportunity, TestContext.Current.CancellationToken);

            quote.Currency = "USD";
            quote.Lines =
            [
                new DocumentLine { Id = "fw", Kind = DocumentLineKind.Item, Name = "Firewall", Quantity = 1m, UnitPrice = 1000m, EstimateOptions = new EstimateLineOptions { UnitCost = 900m } },
                new DocumentLine { Id = "ups", Kind = DocumentLineKind.Item, Name = "Battery backup", Quantity = 1m, UnitPrice = 200m, EstimateOptions = new EstimateLineOptions { Optional = true, Selected = false, UnitCost = 150m } },
                new DocumentLine { Id = "services", Kind = DocumentLineKind.Section, Name = "Managed services", Quantity = 0m, EstimateOptions = new EstimateLineOptions { ConversionTarget = AgreementInvoicingConstants.DraftAgreementTarget } },
                new DocumentLine { Id = "ws", Kind = DocumentLineKind.Recurring, Name = "Workstation support", Quantity = 10m, UnitPrice = 75m, EstimateOptions = new EstimateLineOptions { UnitCost = 40m, Recurrence = new EstimateRecurrence { TermMonths = 12 } } },
            ];

            await services.GetRequiredService<IEstimateManager>().UpdateAsync(quote, cancellationToken: TestContext.Current.CancellationToken);

            return quote.ItemId;
        });

        // Act 2: sending is refused until the margin is approved by someone else.
        var refused = await CommandAsync(tenant, commands => commands.SendAsync(quoteId, TestContext.Current.CancellationToken));
        var submitted = await CommandAsync(tenant, commands => commands.SubmitForApprovalAsync(quoteId, "sales", TestContext.Current.CancellationToken));
        var approved = await CommandAsync(tenant, commands => commands.DecideApprovalAsync(quoteId, true, "finance", "Strategic account", TestContext.Current.CancellationToken));
        var sent = await CommandAsync(tenant, commands => commands.SendAsync(quoteId, TestContext.Current.CancellationToken));

        // Act 3: the customer adds the battery backup and signs.
        var accepted = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IEstimateCommandService>().AcceptAsync(quoteId, new EstimateAcceptanceRequest
        {
            Name = "Pat Doe",
            IpAddress = "203.0.113.9",
            Today = DateOnly.FromDateTime(services.GetRequiredService<IClock>().UtcNow),
            SelectedOptionIds = ["ups"],
        }, TestContext.Current.CancellationToken));

        var again = await CommandAsync(tenant, commands => commands.ConvertSectionAsync(quoteId, "services", null, TestContext.Current.CancellationToken));
        var (estimate, opportunity) = await _host.InTenantAsync(tenant, async services => (
            await services.GetRequiredService<IEstimateManager>().FindByIdAsync(quoteId, TestContext.Current.CancellationToken),
            (await services.GetRequiredService<IContentManager>().GetAsync(opportunityId, VersionOptions.Latest)).Get<OpportunityPart>(nameof(OpportunityPart))));
        var agreements = await AgreementsOfAsync(tenant);

        // Assert: approval.
        Assert.True(refused.NeedsApproval);
        Assert.Equal(EstimateStatus.PendingApproval, submitted.Estimate.Status);
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));

        // Signature and totals: 1,000 + the chosen 200 once, 750 a month.
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));
        Assert.Equal((EstimateStatus.Accepted, 1200m, 750m), (estimate.Status, estimate.Totals.Total, estimate.MonthlyRecurringTotal));
        Assert.Equal(("Pat Doe", AssentHashing.Sha256(estimate.AcceptanceEvidence.DocumentText)), (estimate.AcceptanceEvidence.SignerName, estimate.AcceptanceEvidence.DocumentSha256));

        // One agreement, made once, from the recurring section.
        var agreement = Assert.Single(agreements);
        var conversion = Assert.Single(estimate.Conversions);
        Assert.Equal((EstimateConversionStatus.Done, AgreementsConstants.RecordKind + ":" + agreement.ItemId), (conversion.Status, conversion.TargetRef));
        Assert.True(again.AlreadyDone);
        Assert.Equal((AgreementStatus.Draft, AgreementKinds.RecurringService, "Workstation support", 75m, 40m), (agreement.Status, agreement.Kind, agreement.Additions[0].Description, agreement.Additions[0].UnitPrice, agreement.Additions[0].UnitCost));

        // The opportunity shows the accepted quote.
        Assert.Equal((quoteId, 1200m, 750m), (opportunity.PrimaryQuoteId, opportunity.OneTimeAmount, opportunity.RecurringAmount));
    }

    private Task<EstimateCommandResult> CommandAsync(PsaTenant tenant, Func<IEstimateCommandService, Task<EstimateCommandResult>> command)
        => _host.InTenantAsync(tenant, services => command(services.GetRequiredService<IEstimateCommandService>()));

    private Task<List<Agreement>> AgreementsOfAsync(PsaTenant tenant)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<CrestApps.OrchardCore.Agreements.Services.IAgreementManager>().GetAllAsync(TestContext.Current.CancellationToken))
            .Where(agreement => agreement.AccountId == "acc-w1")
            .ToList());
}
