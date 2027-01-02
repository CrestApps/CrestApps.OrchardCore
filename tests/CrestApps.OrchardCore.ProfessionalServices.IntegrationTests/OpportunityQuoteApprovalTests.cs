using System.Net;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Quotes;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Entities;
using OrchardCore.Lists.Models;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// A quote of an opportunity up to its acceptance, on a real tenant: it is created from the opportunity, its low margin
/// needs the approval of someone other than who submitted it, it is approved and sent, the customer chooses an option and
/// signs, and the opportunity shows the accepted quote's amounts. Only a signed proposal becomes an agreement, so
/// accepting this quote makes none.
/// </summary>
[Collection(ProfessionalServicesCollection.Name)]
public sealed class OpportunityQuoteApprovalTests
{
    private const string OpportunityType = "SalesOpportunity";

    private readonly ProfessionalServicesTestHost _host;

    public OpportunityQuoteApprovalTests(ProfessionalServicesTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task LowMarginQuote_ApprovedByAnother_AcceptedWithAnOption_ShowsOnTheOpportunity()
    {
        // Arrange: margins below 30% need approval; an opportunity in the account acc-margin.
        var tenant = await _host.CreateTenantAsync(InvoicingConstants.Features.Estimates, OmnichannelConstants.Features.Crm);
        await _host.InTenantAsync(tenant, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.Put(new EstimateApprovalSettings { MinimumMarginPercent = 30m });
            await siteService.UpdateSiteSettingsAsync(site);
        });
        var opportunityId = await CreateOpportunityAsync(tenant, "acc-margin");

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
                new DocumentLine { Id = "services", Kind = DocumentLineKind.Section, Name = "Managed services", Quantity = 0m },
                new DocumentLine { Id = "ws", Kind = DocumentLineKind.Recurring, Name = "Workstation support", Quantity = 10m, UnitPrice = 75m, EstimateOptions = new EstimateLineOptions { UnitCost = 40m, Recurrence = new EstimateRecurrence { TermMonths = 12 } } },
            ];

            await services.GetRequiredService<IEstimateManager>().UpdateAsync(quote, cancellationToken: TestContext.Current.CancellationToken);

            return quote.ItemId;
        });

        // Act 2: sending is refused until the margin is approved by someone else.
        var refused = await CommandAsync(tenant, commands => commands.SendAsync(quoteId, TestContext.Current.CancellationToken));
        var submitted = await CommandAsync(tenant, commands => commands.SubmitForApprovalAsync(quoteId, "sales", TestContext.Current.CancellationToken));
        var own = await CommandAsync(tenant, commands => commands.DecideApprovalAsync(quoteId, true, "sales", "Fine.", TestContext.Current.CancellationToken));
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

        var (estimate, opportunity) = await _host.InTenantAsync(tenant, async services => (
            await services.GetRequiredService<IEstimateManager>().FindByIdAsync(quoteId, TestContext.Current.CancellationToken),
            (await services.GetRequiredService<IContentManager>().GetAsync(opportunityId, VersionOptions.Latest)).Get<OpportunityPart>(nameof(OpportunityPart))));
        var agreements = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IAgreementManager>().GetAllAsync(TestContext.Current.CancellationToken));

        // Assert: approval.
        Assert.True(refused.NeedsApproval);
        Assert.Equal(EstimateStatus.PendingApproval, submitted.Estimate.Status);
        Assert.False(own.Succeeded);
        Assert.True(approved.Succeeded, string.Join(" ", approved.Errors));
        Assert.True(sent.Succeeded, string.Join(" ", sent.Errors));

        // Totals: 1,000 + the chosen 200 once, 750 a month.
        Assert.True(accepted.Succeeded, string.Join(" ", accepted.Errors));
        Assert.Equal((EstimateStatus.Accepted, 1200m, 750m), (estimate.Status, estimate.Totals.Total, estimate.MonthlyRecurringTotal));

        // The evidence keeps who signed and the text they signed.
        Assert.Equal((AssentMethod.Typed, "Pat Doe"), (estimate.AcceptanceEvidence.Method, estimate.AcceptanceEvidence.SignerName));
        Assert.Contains("Battery backup", estimate.AcceptanceEvidence.DocumentText, StringComparison.Ordinal);
        Assert.True(AssentHashing.Matches(estimate.AcceptanceEvidence.DocumentText, estimate.AcceptanceEvidence.DocumentSha256));

        // Nothing is converted without being asked.
        Assert.Empty(estimate.Conversions);
        Assert.Empty(agreements);

        // The opportunity shows the accepted quote.
        Assert.Equal((quoteId, 1200m, 750m), (opportunity.PrimaryQuoteId, opportunity.OneTimeAmount, opportunity.RecurringAmount));
    }

    [Fact]
    public async Task AQuoteWaitingInApprovals_IsNotDecidedOnItsPage()
    {
        // Arrange: a policy for estimates, and a quote below the lowest margin submitted for approval.
        var cancellationToken = TestContext.Current.CancellationToken;
        var tenant = await _host.CreateTenantAsync(InvoicingConstants.Features.Estimates, ApprovalsConstants.Features.Approvals);
        await AddPolicyAsync(tenant, stages: 1);
        var estimateId = await CreateLowMarginEstimateAsync(tenant);
        var submitted = await CommandAsync(tenant, commands => commands.SubmitForApprovalAsync(estimateId, "sales", cancellationToken));
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));
        using var client = await _host.CreateClientAsync(tenant);

        // Act: the administrator opens the page, and posts the decision its form used to send.
        var page = await client.GetStringAsync($"Admin/estimates/Detail/{estimateId}", cancellationToken);
        using var posted = await client.PostAsync($"Admin/estimates/DecideApproval/{estimateId}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["approve"] = "true",
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(page),
        }), cancellationToken);

        // Assert: the page links to the request, and both still wait.
        Assert.Contains("Open approval", page, StringComparison.Ordinal);
        Assert.DoesNotContain("DecideApproval", page, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Redirect, posted.StatusCode);

        var (estimate, request) = await _host.InTenantAsync(tenant, async services => (
            await services.GetRequiredService<IEstimateManager>().FindByIdAsync(estimateId, cancellationToken),
            await services.GetRequiredService<IApprovalRequestManager>().FindPendingAsync(InvoicingConstants.ApprovalTypes.Estimate, estimateId, cancellationToken: cancellationToken)));

        Assert.Equal(EstimateStatus.PendingApproval, estimate.Status);
        Assert.NotNull(request);
        Assert.Empty(request.Decisions);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Wrong discount.")]
    public async Task WithdrawingTheRequest_ReturnsTheQuoteToADraft_AndNoOneSkipsTheStages(string reason)
    {
        // Arrange: a policy of two stages, and a quote below the lowest margin waiting for the first.
        var cancellationToken = TestContext.Current.CancellationToken;
        var tenant = await _host.CreateTenantAsync(InvoicingConstants.Features.Estimates, ApprovalsConstants.Features.Approvals);
        await AddPolicyAsync(tenant, stages: 2);
        var estimateId = await CreateLowMarginEstimateAsync(tenant);
        var submitted = await CommandAsync(tenant, commands => commands.SubmitForApprovalAsync(estimateId, "sales", cancellationToken));
        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        // Act: the request is withdrawn, as its page does it, and one approver then tries to approve the quote alone.
        var withdrawn = await _host.InTenantAsync(tenant, async services => await services.GetRequiredService<IApprovalService>().CancelAsync(
            await services.GetRequiredService<IApprovalRequestManager>().FindPendingAsync(InvoicingConstants.ApprovalTypes.Estimate, estimateId, cancellationToken: cancellationToken), reason, cancellationToken));
        var alone = await CommandAsync(tenant, commands => commands.DecideApprovalAsync(estimateId, true, "sam", null, cancellationToken));
        var afterwards = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateManager>().FindByIdAsync(estimateId, cancellationToken).AsTask());
        var sent = await CommandAsync(tenant, commands => commands.SendAsync(estimateId, cancellationToken));
        var again = await CommandAsync(tenant, commands => commands.SubmitForApprovalAsync(estimateId, "sales", cancellationToken));

        // Assert: it is a draft that still needs approval, and submitting it again asks both stages again.
        Assert.True(withdrawn);
        Assert.False(alone.Succeeded);
        Assert.Equal(EstimateStatus.Draft, afterwards.Status);
        Assert.Null(afterwards.MarginApproval);
        Assert.True(sent.NeedsApproval);
        Assert.True(again.Succeeded, string.Join(" ", again.Errors));

        var request = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IApprovalRequestManager>().FindPendingAsync(InvoicingConstants.ApprovalTypes.Estimate, estimateId, cancellationToken: cancellationToken));

        Assert.NotNull(request);
        Assert.Equal(2, request.Stages.Count);
    }

    // Estimates below a margin of 30% need approval, by a policy of one or more stages.
    private async Task AddPolicyAsync(TestTenant tenant, int stages)
        => await _host.InTenantAsync(tenant, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.Put(new EstimateApprovalSettings { MinimumMarginPercent = 30m });
            await siteService.UpdateSiteSettingsAsync(site);

            var policies = services.GetRequiredService<INamedCatalogManager<ApprovalPolicy>>();
            var policy = await policies.NewAsync(cancellationToken: cancellationToken);
            policy.Name = "EstimateMargins";
            policy.Title = "Estimate margins";
            policy.Type = InvoicingConstants.ApprovalTypes.Estimate;

            if (stages == 1)
            {
                policy.RequiredApprovals = 1;
                policy.Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = InvoicingPermissions.ApproveEstimateMargins.Name }];
            }
            else
            {
                policy.Stages = [.. Enumerable.Range(1, stages).Select(number => new ApprovalStage
                {
                    Title = $"Stage {number}",
                    RequiredApprovals = 1,
                    Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Permission, Value = InvoicingPermissions.ApproveEstimateMargins.Name }],
                })];
            }

            await policies.CreateAsync(policy, cancellationToken);
        });

    // A draft whose only line makes a margin of 10%.
    private Task<string> CreateLowMarginEstimateAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var cancellationToken = TestContext.Current.CancellationToken;
            var estimates = services.GetRequiredService<IEstimateManager>();
            var estimate = await estimates.NewAsync(cancellationToken: cancellationToken);
            estimate.Currency = "USD";
            estimate.BillTo = new DocumentParty { Contact = new ContactInfo { Name = "Pat Doe", Email = "pat@example.com" } };
            estimate.Lines = [new DocumentLine { Id = "fw", Kind = DocumentLineKind.Item, Name = "Firewall", Quantity = 1m, UnitPrice = 1000m, EstimateOptions = new EstimateLineOptions { UnitCost = 900m } }];
            await estimates.CreateAsync(estimate, cancellationToken);

            return estimate.ItemId;
        });

    private Task<EstimateCommandResult> CommandAsync(TestTenant tenant, Func<IEstimateCommandService, Task<EstimateCommandResult>> command)
        => _host.InTenantAsync(tenant, services => command(services.GetRequiredService<IEstimateCommandService>()));

    // Defines the opportunity content type and creates a published opportunity in an account.
    private async Task<string> CreateOpportunityAsync(TestTenant tenant, string accountId)
    {
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IContentDefinitionManager>().AlterTypeDefinitionAsync(OpportunityType, type => type
            .WithPart(OmnichannelConstants.ContentParts.Opportunity)
            .Creatable()
            .Listable()));

        return await _host.InTenantAsync(tenant, async services =>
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
