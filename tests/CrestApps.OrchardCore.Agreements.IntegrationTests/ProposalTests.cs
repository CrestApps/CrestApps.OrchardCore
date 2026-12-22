using System.Net;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Proposals;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Proposals.Services;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Agreements.IntegrationTests;

/// <summary>
/// Proposals on a real tenant: sent by staff, signed on the public page together with the master agreement, and turned once
/// into exactly the agreement and the first invoice that were signed.
/// </summary>
[Collection(AgreementsCollection.Name)]
public sealed class ProposalTests
{
    private const string Theme = "CrestApps.OrchardCore.StorefrontTheme";

    private static readonly string[] _features =
    [
        UsersConstants.Feature.Account,
        AccountsConstants.MembersFeature,
        CheckoutConstants.Features.TestProvider,
        ProposalsConstants.Features.Area,
        Theme,
    ];

    private readonly AgreementsTestHost _host;

    public ProposalTests(AgreementsTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task ASignedProposal_BecomesExactlyWhatWasSigned_Once()
    {
        // Arrange: 10 hours a month at 750, setup for 500, and 120 for an hour past them, for a year.
        var tenant = await CreateTenantAsync();
        var accountId = await CreateAccountAsync(tenant);
        var estimateId = await CreateProposalAsync(tenant, accountId);
        await SendAsync(tenant, estimateId);
        var url = await GetUrlAsync(tenant, estimateId);
        using var client = await _host.Host.CreateClientAsync(tenant.BaseAddress, cancellationToken: TestContext.Current.CancellationToken);
        using var otherTab = await _host.Host.CreateClientAsync(tenant.BaseAddress, cancellationToken: TestContext.Current.CancellationToken);

        // Act: the same form in two tabs, posted at once, and once more after that.
        var page = await GetAsync(client, url);
        var form = FillIn(TestForm.Read(page, "/proposals/sign/"));
        var otherForm = FillIn(TestForm.Read(await GetAsync(otherTab, url), "/proposals/sign/"));
        await Task.WhenAll(PostAsync(client, form), PostAsync(otherTab, otherForm));
        await PostAsync(client, form);
        var (again, both) = (await ConvertAsync(tenant, estimateId), await Task.WhenAll(ConvertAsync(tenant, estimateId), ConvertAsync(tenant, estimateId)));

        // Assert: what the page showed, with the merge fields filled in.
        Assert.Contains("data-proposal-page=\"Open\"", page, StringComparison.Ordinal);
        Assert.Contains("Fabrikam pays USD 750.00 each month and USD 120.00 for each hour past what is included.", WebUtility.HtmlDecode(page), StringComparison.Ordinal);
        Assert.Contains("data-proposal-page=\"Signed\"", await GetAsync(client, url), StringComparison.Ordinal);

        // Assert: one agreement, exactly as signed.
        Assert.True(again.IsConverted && both.All(result => result.IsConverted), again.Error);
        var agreement = Assert.Single(await ListAgreementsAsync(tenant));
        Assert.Equal((AgreementStatus.Active, accountId, "USD", "Managed services"), (agreement.Status, agreement.AccountId, agreement.Currency, agreement.Name));
        Assert.Equal((agreement.StartDate.AddMonths(12).AddDays(-1), again.Conversion.AgreementId), (agreement.EndDate, agreement.ItemId));
        Assert.Equal((1m, 750m, AdditionFrequency.Month), (agreement.Additions[0].Quantity, agreement.Additions[0].UnitPrice, agreement.Additions[0].Frequency));
        Assert.Equal((EntitlementKind.Hours, EntitlementPeriod.Month, 600m, 120m), (agreement.Entitlements[0].Kind, agreement.Entitlements[0].Period, agreement.Entitlements[0].Amount, agreement.Entitlements[0].OverageRate));
        Assert.True(agreement.TryGet<AgreementBillingTerms>(out var billing));
        Assert.Equal((AgreementCollectionMode.Manual, agreement.StartDate), (billing.CollectionMode, billing.BillFrom));

        // Assert: one first invoice of the one-time work, which waits for someone, and the first month from the agreement.
        var invoices = await ListInvoicesAsync(tenant);
        Assert.Equal([500m, 750m], invoices.Select(invoice => invoice.Totals.Total).Order());
        var first = Assert.Single(invoices, invoice => invoice.ItemId == again.Conversion.InvoiceId);
        Assert.Equal((500m, InvoiceStatus.Draft), (first.Totals.Total, first.Status));
        Assert.Null(again.Conversion.InvoiceProblem);

        // Assert: the estimate keeps the signature.
        var estimate = await FindAsync(tenant, estimateId);
        Assert.Equal(("Pat Doe", EstimateStatus.Invoiced), (estimate.AcceptanceEvidence.SignerName, estimate.Status));
    }

    [Fact]
    public async Task AConversionThatStoppedHalfway_IsFinished_WithoutMakingAnythingTwice()
    {
        // Arrange: converted, then set back to the moment before each step was noted, as a crash leaves it.
        var tenant = await CreateTenantAsync();
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant));
        await SendAsync(tenant, estimateId);
        await SignAsync(tenant, estimateId);
        await ChangeAsync(tenant, estimateId, estimate =>
        {
            var conversion = estimate.GetProposalConversion();
            conversion.ConvertedUtc = null;
            conversion.AnnouncedUtc = null;
            conversion.AgreementId = null;
            conversion.InvoiceId = null;
            conversion.NextAttemptUtc = DateTime.UtcNow.AddMinutes(-1);
            estimate.Put(conversion);
            estimate.Conversions.Clear();
        });

        // Act: the background task picks it up.
        var converted = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProposalConversionService>().ConvertDueAsync(TestContext.Current.CancellationToken));
        var idle = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProposalConversionService>().ConvertDueAsync(TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal((1, 0), (converted, idle));
        Assert.Single(await ListAgreementsAsync(tenant));
        Assert.Equal(2, (await ListInvoicesAsync(tenant)).Length);
        var stored = (await FindAsync(tenant, estimateId)).GetProposalConversion();
        Assert.True(stored.IsDone());
        Assert.NotNull(stored.InvoiceId);
    }

    [Fact]
    public async Task WhatWasSentStays_WhateverChangesAfterIt()
    {
        // Arrange: a type with 10 hours at 100 past them, used by the proposal.
        var tenant = await CreateTenantAsync();
        var typeId = await _host.InTenantAsync(tenant, async services =>
        {
            var types = services.GetRequiredService<IAgreementTypeManager>();
            var type = await types.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            type.Name = "Standard care";
            type.Entitlements = [new AgreementEntitlement { Id = "h", Name = "Support", Kind = EntitlementKind.Hours, Period = EntitlementPeriod.Month, Amount = 600m, OverageRate = 100m }];
            await types.CreateAsync(type, TestContext.Current.CancellationToken);

            return type.ItemId;
        });
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant), change: (_, terms) =>
        {
            terms.AgreementTypeId = typeId;
            terms.IncludedHours = null;
            terms.OverageRate = null;
        });
        await SendAsync(tenant, estimateId);

        // Act: the type changes, then the client signs.
        await _host.InTenantAsync(tenant, async services =>
        {
            var types = services.GetRequiredService<IAgreementTypeManager>();
            var type = await types.FindByIdAsync(typeId, TestContext.Current.CancellationToken);

            type.Entitlements[0].Amount = 60m;
            type.Entitlements[0].OverageRate = 999m;
            await types.UpdateAsync(type, cancellationToken: TestContext.Current.CancellationToken);
        });
        await SignAsync(tenant, estimateId);

        // Assert
        var agreement = Assert.Single(await ListAgreementsAsync(tenant));
        Assert.Equal((600m, 100m), (agreement.Entitlements[0].Amount, agreement.Entitlements[0].OverageRate));
    }

    [Fact]
    public async Task AProposalThatIsNotWhatWasSigned_MakesNothing()
    {
        // Arrange: someone writes another price into the record between the signature and the conversion.
        var tenant = await CreateTenantAsync();
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant));
        await SendAsync(tenant, estimateId);
        await GetPageAsync(tenant, estimateId);
        await ChangeAsync(tenant, estimateId, estimate =>
        {
            var offer = estimate.GetProposalOffer();
            offer.AgreementJson = offer.AgreementJson.Replace("750", "9750", StringComparison.Ordinal);
            estimate.Put(offer);
        });

        // Act
        await SignRequestAsync(tenant, (await FindAsync(tenant, estimateId)).GetProposalSigning().RequestId);
        var result = await ConvertAsync(tenant, estimateId);

        // Assert
        Assert.False(result.IsConverted);
        Assert.NotNull(result.Error);
        Assert.Empty(await ListAgreementsAsync(tenant));
        Assert.Empty(await ListInvoicesAsync(tenant));
    }

    [Fact]
    public async Task TheMasterAgreement_IsSignedWithTheFirstProposal_AndAgainOnlyForANewVersion()
    {
        // Arrange
        var tenant = await CreateTenantAsync();
        var documentId = await UseMasterAgreementAsync(tenant);
        var accountId = await CreateAccountAsync(tenant);
        var first = await CreateProposalAsync(tenant, accountId);
        var second = await CreateProposalAsync(tenant, accountId);
        var third = await CreateProposalAsync(tenant, accountId);

        // Act and assert: both at once.
        await SendAsync(tenant, first);
        Assert.Contains("We are liable for nothing.", await GetPageAsync(tenant, first), StringComparison.Ordinal);
        await SignAsync(tenant, first);
        Assert.Single(await ListAgreementsAsync(tenant));

        // Act and assert: signed already.
        await SendAsync(tenant, second);
        Assert.DoesNotContain("We are liable for nothing.", await GetPageAsync(tenant, second), StringComparison.Ordinal);
        await SignAsync(tenant, second);
        Assert.Equal(2, (await ListAgreementsAsync(tenant)).Length);

        // Act and assert: a new version that needs a new signature.
        await SendAsync(tenant, third);
        await _host.InTenantAsync(tenant, async services =>
        {
            var documents = services.GetRequiredService<WaiverDocumentStore>();
            var document = await documents.FindByIdAsync(documentId, TestContext.Current.CancellationToken);

            document.Versions.Add(new WaiverDocumentVersion { Number = 2, Body = "<p>We are liable for a little.</p>", PublishedUtc = DateTime.UtcNow, RequiresResign = true });
            await documents.UpdateAsync(document, TestContext.Current.CancellationToken);
        });
        Assert.Contains("We are liable for a little.", await GetPageAsync(tenant, third), StringComparison.Ordinal);
        await SignAsync(tenant, third);
        Assert.Equal(3, (await ListAgreementsAsync(tenant)).Length);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhenOneOfTheTwoIsSigned_NothingIsMade_UntilTheClientReturnsForTheOther(bool proposalFirst)
    {
        // Arrange
        var tenant = await CreateTenantAsync();
        await UseMasterAgreementAsync(tenant);
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant));
        await SendAsync(tenant, estimateId);
        await GetPageAsync(tenant, estimateId);
        var signing = (await FindAsync(tenant, estimateId)).GetProposalSigning();

        // Act: one of them is signed on its own, as after a crash between the two.
        await SignRequestAsync(tenant, proposalFirst ? signing.RequestId : signing.WaiverRequestId);
        await ConvertAsync(tenant, estimateId);

        // Assert
        Assert.Empty(await ListAgreementsAsync(tenant));
        Assert.Empty(await ListInvoicesAsync(tenant));
        var page = await GetPageAsync(tenant, estimateId);
        Assert.Contains("data-proposal-page=\"Open\"", page, StringComparison.Ordinal);
        Assert.Equal(proposalFirst, page.Contains("data-proposal-half-signed", StringComparison.Ordinal));
        Assert.Equal(!proposalFirst, page.Contains("name=\"AgreesToProposal\"", StringComparison.Ordinal));
        Assert.Equal(proposalFirst, page.Contains("name=\"AgreesToWaiver\"", StringComparison.Ordinal));

        // Act: the client returns.
        await SignAsync(tenant, estimateId);

        // Assert
        Assert.Single(await ListAgreementsAsync(tenant));
        Assert.True((await FindAsync(tenant, estimateId)).GetProposalConversion().IsDone());
    }

    [Theory]
    [InlineData("Expired")]
    [InlineData("Withdrawn")]
    [InlineData("Declined")]
    [InlineData("Replaced")]
    public async Task AProposalThatIsOver_CannotBeSigned(string state)
    {
        // Arrange: the client has the page open when it ends.
        var tenant = await CreateTenantAsync();
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant));
        await SendAsync(tenant, estimateId);
        var url = await GetUrlAsync(tenant, estimateId);
        using var client = await _host.Host.CreateClientAsync(tenant.BaseAddress, cancellationToken: TestContext.Current.CancellationToken);
        var form = FillIn(TestForm.Read(await GetAsync(client, url), "/proposals/sign/"));
        var requestId = (await FindAsync(tenant, estimateId)).GetProposalSigning().RequestId;

        switch (state)
        {
            case "Expired":
                await ChangeAsync(tenant, estimateId, estimate => estimate.ExpiryDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-2));

                break;
            case "Declined":
                var decline = TestForm.Read(await GetAsync(client, url), "/proposals/decline/");
                await PostAsync(client, decline);

                break;
            default:
                var result = await _host.InTenantAsync(tenant, services =>
                {
                    var commands = services.GetRequiredService<IEstimateCommandService>();

                    return state == "Withdrawn"
                        ? commands.CancelAsync(estimateId, null, TestContext.Current.CancellationToken)
                        : commands.ReviseAsync(estimateId, TestContext.Current.CancellationToken);
                });
                Assert.True(result.Succeeded, string.Join(" ", result.Errors));

                break;
        }

        // Act: the open page is posted, and the request behind it signed on its own page.
        await PostAsync(client, form);
        await ConvertAsync(tenant, estimateId);

        // Assert
        var page = await GetAsync(client, url);
        Assert.Contains($"data-proposal-page=\"{state}\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain("Managed services", page, StringComparison.Ordinal);
        Assert.Empty(await ListAgreementsAsync(tenant));
        Assert.Empty(await ListInvoicesAsync(tenant));

        if (state != "Expired")
        {
            var request = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ISignatureRequestService>().FindAsync(requestId, TestContext.Current.CancellationToken));
            Assert.NotEqual(SignatureRequestStatus.Pending, request.Status);
        }
    }

    [Fact]
    public async Task ASignedProposal_CannotBeWithdrawnRevisedOrMarkedAccepted()
    {
        // Arrange: signed, and waiting for the master agreement.
        var tenant = await CreateTenantAsync();
        await UseMasterAgreementAsync(tenant);
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant));
        await SendAsync(tenant, estimateId);
        await GetPageAsync(tenant, estimateId);
        await SignRequestAsync(tenant, (await FindAsync(tenant, estimateId)).GetProposalSigning().RequestId);

        // Act
        var results = new List<EstimateCommandResult>();

        foreach (var command in new Func<IEstimateCommandService, Task<EstimateCommandResult>>[]
        {
            commands => commands.CancelAsync(estimateId, null, TestContext.Current.CancellationToken),
            commands => commands.DeclineAsync(estimateId, null, TestContext.Current.CancellationToken),
            commands => commands.ReviseAsync(estimateId, TestContext.Current.CancellationToken),
            commands => commands.AcceptAsync(estimateId, new EstimateAcceptanceRequest { Name = "Pat Doe", Today = DateOnly.FromDateTime(DateTime.UtcNow) }, TestContext.Current.CancellationToken),
            commands => commands.ConvertAsync(estimateId, EstimateConversion.Full, TestContext.Current.CancellationToken),
        })
        {
            results.Add(await _host.InTenantAsync(tenant, services => command(services.GetRequiredService<IEstimateCommandService>())));
        }

        // Assert
        Assert.All(results, result => Assert.False(result.Succeeded));
        Assert.Equal(EstimateStatus.Sent, (await FindAsync(tenant, estimateId)).Status);
        Assert.Empty(await ListInvoicesAsync(tenant));
    }

    [Fact]
    public async Task OnlyThoseWithTheLinkOrThePermission_SeeIt_AndNobodySendsTermsTheyMayNotSet()
    {
        // Arrange: a clerk who may manage estimates only.
        var tenant = await CreateTenantAsync();
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant));
        await _host.InTenantAsync(tenant, async services =>
        {
            var role = new Role { RoleName = "Clerk" };
            role.RoleClaims.Add(new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = "AccessAdminPanel" });
            role.RoleClaims.Add(new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = InvoicingPermissions.ManageEstimates.Name });
            Assert.True((await services.GetRequiredService<RoleManager<IRole>>().CreateAsync(role)).Succeeded);
        });
        await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateUserAsync(services, "clerk", "Clerk"));
        await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateUserAsync(services, "someone"));
        using var clerk = await _host.Host.CreateClientAsync(tenant.BaseAddress, "clerk", cancellationToken: TestContext.Current.CancellationToken);

        // Act 1: the clerk saves the editor, with terms their page doesn't let them change, and sends it.
        // The editor's form has no action: a browser posts it to the page's own address.
        var path = $"Admin/estimates/Edit/{estimateId}";
        var editor = (await GetAsync(clerk, path)).Replace("<form method=\"post\" class=\"no-multisubmit\">", $"<form method=\"post\" action=\"{path}\">", StringComparison.Ordinal);
        var (action, fields) = TestForm.Read(editor, "/estimates/edit/");
        await PostAsync(clerk, (action, [.. fields, new("ProposalTerms.OverageRate", "1"), new("ProposalTerms.TermMonths", "99"), new("ProposalTerms.CollectionMode", nameof(AgreementCollectionMode.AutoPay)), new("ProposalTerms.IssueFirstInvoice", "true")]));
        var token = OrchardTestHost.AntiforgeryToken(await GetAsync(clerk, $"Admin/estimates/Detail/{estimateId}"));
        await PostAsync(clerk, ($"Admin/estimates/Send/{estimateId}", [new("__RequestVerificationToken", token)]));

        // Assert: nothing they may not set changed, and it isn't sent.
        var estimate = await FindAsync(tenant, estimateId);
        var terms = estimate.GetProposalTerms();
        Assert.Equal((EstimateStatus.Draft, 120m, 12, null, false), (estimate.Status, terms.OverageRate, terms.TermMonths, terms.CollectionMode, terms.IssueFirstInvoice));

        // Act 2: sent by an administrator, and opened by others.
        await SendAsync(tenant, estimateId);
        var url = await GetUrlAsync(tenant, estimateId);
        using var visitor = await _host.Host.CreateClientAsync(tenant.BaseAddress, cancellationToken: TestContext.Current.CancellationToken);
        using var someone = await _host.Host.CreateClientAsync(tenant.BaseAddress, "someone", cancellationToken: TestContext.Current.CancellationToken);
        var guessed = await GetAsync(visitor, $"proposals/view/{estimateId}");
        var wrongPerson = await GetAsync(someone, url);
        using var copy = await visitor.GetAsync(url.Replace("/view/", "/signed/", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        using var admin = await someone.GetAsync($"Admin/estimates/Detail/{estimateId}", TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("data-proposal-page=\"Invalid\"", guessed, StringComparison.Ordinal);
        Assert.Contains("data-proposal-page=\"WrongPerson\"", wrongPerson, StringComparison.Ordinal);
        Assert.All(new[] { guessed, wrongPerson }, page => Assert.DoesNotContain("Managed services", page, StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.NotFound, copy.StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, admin.StatusCode);
    }

    [Theory]
    [InlineData("deposit", "Say how much the deposit is")]
    [InlineData("field", "Client.Nmae")]
    [InlineData("expiry", "has passed")]
    [InlineData("sections", "one section")]
    public async Task AProposalThatCouldNotBeKept_IsNotSent_AndSaysWhy(string flaw, string reason)
    {
        // Arrange
        var tenant = await CreateTenantAsync();
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant), (estimate, _) =>
        {
            switch (flaw)
            {
                case "deposit":
                    estimate.OnAcceptance = EstimateConversion.Deposit;

                    break;
                case "field":
                    estimate.Terms = "{{ Client.Nmae }} pays.";

                    break;
                case "expiry":
                    estimate.ExpiryDate = new DateOnly(2020, 1, 1);

                    break;
                default:
                    estimate.Lines.Insert(0, new DocumentLine { Id = "hosting", Kind = DocumentLineKind.Recurring, Name = "Hosting", Quantity = 1m, UnitPrice = 50m, EstimateOptions = new EstimateLineOptions { Recurrence = new EstimateRecurrence { Frequency = EstimateRecurringFrequency.Month } } });

                    break;
            }
        });
        using var client = await _host.CreateAdminClientAsync(tenant);
        var page = await GetAsync(client, $"Admin/estimates/Detail/{estimateId}");

        // Act
        await PostAsync(client, ($"Admin/estimates/Send/{estimateId}", [new("__RequestVerificationToken", OrchardTestHost.AntiforgeryToken(page))]));
        var after = WebUtility.HtmlDecode(await GetAsync(client, $"Admin/estimates/Detail/{estimateId}"));
        var estimate = await FindAsync(tenant, estimateId);

        // Assert
        Assert.Contains(reason, after, StringComparison.Ordinal);
        Assert.Equal((EstimateStatus.Draft, null, null), (estimate.Status, estimate.GetProposalOffer(), estimate.Number));
    }

    [Fact]
    public async Task APaidAudit_IsTakenOffTheFirstInvoice_AsTheProposalSays()
    {
        // Arrange: an audit of 200, paid ahead.
        var tenant = await CreateTenantAsync();
        var accountId = await CreateAccountAsync(tenant);
        var auditId = await PayAuditAsync(tenant, accountId, 200m);
        var estimateId = await CreateProposalAsync(tenant, accountId, change: (_, terms) => terms.IssueFirstInvoice = true);

        // Act
        await SendAsync(tenant, estimateId);
        await SignAsync(tenant, estimateId);

        // Assert: 500 less 200, issued because the proposal said so.
        var estimate = await FindAsync(tenant, estimateId);
        var conversion = estimate.GetProposalConversion();
        Assert.Equal((300m, null), (estimate.GetProposalOffer().FirstInvoiceTotal, conversion.InvoiceProblem));
        var invoice = Assert.Single(await ListInvoicesAsync(tenant), invoice => invoice.ItemId == conversion.InvoiceId);
        Assert.Equal((300m, InvoiceStatus.Open), (invoice.Totals.Total, invoice.Status));
        Assert.Equal(auditId, Assert.Single(invoice.Lines, line => line.Kind == DocumentLineKind.Deposit).SourceId);
    }

    [Fact]
    public async Task ARenewalByProposal_RenewsTheAgreementOnceSigned()
    {
        // Arrange: an agreement that ends in ten days and renews by a proposal.
        var tenant = await CreateTenantAsync();
        var accountId = await CreateAccountAsync(tenant);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var agreementId = await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            agreement.Name = "Managed services";
            agreement.AccountId = accountId;
            agreement.Currency = "USD";
            agreement.TimeZoneId = "UTC";
            agreement.Status = AgreementStatus.Active;
            agreement.EndDate = today.AddDays(10);
            agreement.StartDate = agreement.EndDate.Value.AddDays(1).AddMonths(-12);
            agreement.RenewalPolicy = new AgreementRenewalPolicy { ByProposal = true, UpliftPercent = 10m };
            agreement.Additions = [new AgreementAddition { Id = "support", Description = "Support", Quantity = 1m, UnitPrice = 300m, UnitCost = 100m }];

            var validation = await manager.ValidateAsync(agreement, TestContext.Current.CancellationToken);
            Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement.ItemId;
        });

        // Act 1: made from the agreement, twice.
        var created = await RenewAsync(tenant, agreementId);
        var again = await RenewAsync(tenant, agreementId);

        // Assert: one draft at the price of the next term, for someone to check.
        Assert.True(created.Succeeded, string.Join(" ", created.Errors));
        Assert.Equal((true, created.Estimate.ItemId), (again.AlreadyDone, again.Estimate.ItemId));
        var draft = await FindAsync(tenant, created.Estimate.ItemId);
        Assert.Equal((EstimateStatus.Draft, 330m, today.AddDays(10)), (draft.Status, Assert.Single(draft.Lines).UnitPrice, draft.ExpiryDate));

        // Act 2: sent and signed.
        await ChangeAsync(tenant, draft.ItemId, estimate =>
        {
            var terms = estimate.GetProposalTerms();
            terms.SignerName = "Pat Doe";
            terms.SignerEmail = "pat@example.com";
            estimate.Put(terms);
        });
        await SendAsync(tenant, draft.ItemId);
        await SignAsync(tenant, draft.ItemId);

        // Assert: a new version of the same agreement, from the day after the old one ends.
        var agreements = await ListAgreementsAsync(tenant);
        Assert.Equal(2, agreements.Length);
        var old = agreements.Single(agreement => agreement.ItemId == agreementId);
        var renewal = agreements.Single(agreement => agreement.ItemId != agreementId);
        Assert.Equal((agreementId, renewal.ItemId), (renewal.ParentAgreementId, old.RenewedById));
        Assert.Equal((today.AddDays(11), 330m, 100m), (renewal.StartDate, renewal.Additions[0].UnitPrice, renewal.Additions[0].UnitCost));
        Assert.True((await FindAsync(tenant, draft.ItemId)).GetProposalConversion().IsDone());
    }

    [Fact]
    public async Task TheSettings_AreSavedFromTheAdminAndFromARecipe()
    {
        // Arrange
        var tenant = await CreateTenantAsync();
        var documentId = await AddDocumentAsync(tenant);
        using var client = await _host.CreateAdminClientAsync(tenant);
        var path = $"Admin/Settings/{ProposalsConstants.SettingsGroupId}";

        // Act
        var (action, fields) = TestForm.Read(await GetAsync(client, path), $"/Settings/{ProposalsConstants.SettingsGroupId}");
        await PostAsync(client, (action, [.. fields.Where(field => field.Key != "ISite.ProposalSettings.MasterAgreementDocumentId"), new("ISite.ProposalSettings.MasterAgreementDocumentId", documentId)]));
        var saved = await ReadSettingsAsync(tenant);
        await _host.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "Proposals",
            ["steps"] = new JsonArray(new JsonObject
            {
                ["name"] = "Settings",
                [nameof(ProposalSettings)] = new JsonObject { [nameof(ProposalSettings.SendRenewalProposals)] = true },
            }),
        });
        var imported = await ReadSettingsAsync(tenant);

        // Assert
        Assert.Equal((documentId, false), (saved.MasterAgreementDocumentId, saved.SendRenewalProposals));
        Assert.Equal((null, true), (imported.MasterAgreementDocumentId, imported.SendRenewalProposals));
    }

    [Fact]
    public async Task AnUnsignedProposal_IsFollowedUp_UntilItIsSignedOrWithdrawn()
    {
        // Arrange
        var tenant = await CreateTenantAsync(FollowUpsConstants.Features.FollowUps);
        var accountId = await CreateAccountAsync(tenant);
        var signedId = await CreateProposalAsync(tenant, accountId);
        var withdrawnId = await CreateProposalAsync(tenant, accountId);
        await SendAsync(tenant, signedId);
        await SendAsync(tenant, withdrawnId);

        // Act
        var before = await ListFollowUpsAsync(tenant, signedId);
        await SignAsync(tenant, signedId);
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().CancelAsync(withdrawnId, "Not needed", TestContext.Current.CancellationToken));

        // Assert
        var followUp = Assert.Single(before);
        Assert.Equal((ProposalsConstants.FollowUpKind, FollowUpState.Active), (followUp.Kind, followUp.State));
        Assert.Equal([TimeSpan.FromDays(2), TimeSpan.FromDays(5), TimeSpan.FromDays(10)], followUp.Steps.Select(step => step.Offset));
        Assert.Equal(FollowUpState.Canceled, Assert.Single(await ListFollowUpsAsync(tenant, signedId)).State);
        Assert.Equal(FollowUpState.Canceled, Assert.Single(await ListFollowUpsAsync(tenant, withdrawnId)).State);
    }

    [Fact]
    public async Task APrivacyRequestForAContact_FindsTheProposalSentToAnotherAddressOfTheirs()
    {
        // Arrange: sent to pat@example.com for a CRM contact whose own e-mail is another one.
        var tenant = await CreateTenantAsync();
        var contact = new PartyRef(PartyKinds.Contact, "4contact000000000000000000");
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant), (_, terms) => terms.SignerParty = contact);
        await SendAsync(tenant, estimateId);
        await GetPageAsync(tenant, estimateId);
        PersonalDataSubject Subject()
        {
            var subject = new PersonalDataSubject(email: "pat.doe@example.org");
            subject.AddParty(contact);

            return subject;
        }

        // Act
        var export = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IPersonalDataService>().ExportAsync(Subject(), TestContext.Current.CancellationToken));
        var stranger = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IPersonalDataService>().ExportAsync(new PersonalDataSubject(email: "pat.doe@example.org"), TestContext.Current.CancellationToken));
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IPersonalDataService>().AnonymizeAsync(Subject(), "erased", TestContext.Current.CancellationToken));
        var estimate = await FindAsync(tenant, estimateId);

        // Assert
        Assert.Contains(export.Records, record => record.Id == estimateId && record.Fields["SignerEmail"] == "pat@example.com");
        Assert.DoesNotContain(stranger.Records, record => record.Id == estimateId);
        Assert.Null(estimate.GetProposalOffer().Signer.Email);
        Assert.True(estimate.GetProposalOffer().Signer.Party.IsEmpty);

        // Assert: the link shows nothing to sign, since what it offered is gone.
        Assert.DoesNotContain("data-proposal-form", await GetPageAsync(tenant, estimateId), StringComparison.Ordinal);
    }

    private Task<IReadOnlyList<FollowUp>> ListFollowUpsAsync(TestTenant tenant, string estimateId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IFollowUpService>().ListBySubjectAsync(ProposalSignatures.OwnerOf(estimateId), TestContext.Current.CancellationToken));

    private async Task<TestTenant> CreateTenantAsync(params string[] more)
    {
        var tenant = await _host.CreateTenantAsync([.. _features, .. more]);

        // A public page has no layout without a theme.
        await _host.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "ProposalsTheme",
            ["steps"] = new JsonArray(new JsonObject { ["name"] = "Themes", ["Site"] = Theme }),
        });

        return tenant;
    }

    private Task<string> CreateAccountAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var account = await contentManager.NewAsync(AccountsConstants.ContentTypes.Account);
            account.DisplayText = "Fabrikam";
            await contentManager.CreateAsync(account, VersionOptions.Published);

            return account.ContentItemId;
        });

    private Task<string> CreateProposalAsync(TestTenant tenant, string accountId, Action<Estimate, ProposalTerms> change = null)
        => _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();
            var estimate = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            var terms = new ProposalTerms
            {
                RequiresSignature = true,
                AgreementName = "Managed services",
                TermMonths = 12,
                IncludedHours = 10m,
                OverageRate = 120m,
                SignerName = "Pat Doe",
                SignerEmail = "pat@example.com",
            };

            estimate.Currency = "USD";
            estimate.BillTo.Party = new PartyRef(PartyKinds.Account, accountId);
            estimate.BillTo.Contact = new() { Name = "Fabrikam", Email = "ap@example.com" };
            estimate.Terms = "{{ Client.Name }} pays {{ Plan.Price }} and {{ Plan.OverageRate }} for each hour past what is included.";
            estimate.Lines =
            [
                new DocumentLine { Id = "setup", Name = "Setup", Quantity = 1m, UnitPrice = 500m },
                new DocumentLine { Id = "services", Kind = DocumentLineKind.Section, Name = "Managed services" },
                new DocumentLine { Id = "support", Kind = DocumentLineKind.Recurring, Name = "Support", Quantity = 1m, UnitPrice = 750m, EstimateOptions = new EstimateLineOptions { Recurrence = new EstimateRecurrence { Frequency = EstimateRecurringFrequency.Month } } },
            ];
            change?.Invoke(estimate, terms);
            estimate.Put(terms);

            await manager.CreateAsync(estimate, TestContext.Current.CancellationToken);

            return estimate.ItemId;
        });

    // From the estimate's page, as an administrator does.
    private async Task SendAsync(TestTenant tenant, string estimateId)
    {
        using var client = await _host.CreateAdminClientAsync(tenant);
        var page = await GetAsync(client, $"Admin/estimates/Detail/{estimateId}");
        await PostAsync(client, ($"Admin/estimates/Send/{estimateId}", [new("__RequestVerificationToken", OrchardTestHost.AntiforgeryToken(page))]));
        var estimate = await FindAsync(tenant, estimateId);

        Assert.True(estimate.Status == EstimateStatus.Sent, "It wasn't sent: " + await GetAsync(client, $"Admin/estimates/Detail/{estimateId}"));
    }

    // The path of the public page, from the link staff share.
    private Task<string> GetUrlAsync(TestTenant tenant, string estimateId)
        => _host.InTenantAsync(tenant, async services =>
        {
            var estimate = await services.GetRequiredService<IEstimateStore>().FindByIdAsync(estimateId, TestContext.Current.CancellationToken);

            return "proposals/view/" + await services.GetRequiredService<EstimateShareLinkService>().CreateTokenAsync(estimate);
        });

    private async Task<string> GetPageAsync(TestTenant tenant, string estimateId)
    {
        using var client = await _host.Host.CreateClientAsync(tenant.BaseAddress, cancellationToken: TestContext.Current.CancellationToken);

        return await GetAsync(client, await GetUrlAsync(tenant, estimateId));
    }

    private async Task SignAsync(TestTenant tenant, string estimateId)
    {
        using var client = await _host.Host.CreateClientAsync(tenant.BaseAddress, cancellationToken: TestContext.Current.CancellationToken);
        var url = await GetUrlAsync(tenant, estimateId);

        await PostAsync(client, FillIn(TestForm.Read(await GetAsync(client, url), "/proposals/sign/")));
        Assert.Contains("data-proposal-page=\"Signed\"", await GetAsync(client, url), StringComparison.Ordinal);
        Assert.Null((await FindAsync(tenant, estimateId)).GetProposalConversion()?.Error);
    }

    // As the client's browser posts it: every box ticked, and the name typed.
    private static (string Action, List<KeyValuePair<string, string>> Fields) FillIn((string Action, List<KeyValuePair<string, string>> Fields) form)
    {
        string[] replaced = ["SignerName", "Method", "TypedName", "AgreesToProposal", "AgreesToWaiver"];

        return (form.Action,
        [
            .. form.Fields.Where(field => !replaced.Contains(field.Key)),
            new("SignerName", "Pat Doe"),
            new("Method", nameof(AssentMethod.Typed)),
            new("TypedName", "Pat Doe"),
            new("AgreesToProposal", "true"),
            new("AgreesToWaiver", "true"),
        ]);
    }

    // Signs one request on its own, as on the page of Signatures.
    private async Task SignRequestAsync(TestTenant tenant, string requestId)
    {
        var result = await _host.InTenantAsync(tenant, async services =>
        {
            var requests = services.GetRequiredService<ISignatureRequestService>();
            var request = await requests.FindAsync(requestId, TestContext.Current.CancellationToken);

            return await requests.SignAsync(
                services.GetRequiredService<SignatureLinks>().CreateToken(request),
                new SignatureSubmission { Method = AssentMethod.Typed, SignerName = "Pat Doe", TypedName = "Pat Doe", Agreed = true },
                TestContext.Current.CancellationToken);
        });

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
    }

    private Task<ProposalConversionResult> ConvertAsync(TestTenant tenant, string estimateId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IProposalConversionService>().ConvertAsync(estimateId, TestContext.Current.CancellationToken));

    private Task<EstimateCommandResult> RenewAsync(TestTenant tenant, string agreementId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IProposalRenewalService>().CreateAsync(agreementId, cancellationToken: TestContext.Current.CancellationToken));

    private Task ChangeAsync(TestTenant tenant, string estimateId, Action<Estimate> change)
        => _host.InTenantAsync(tenant, async services =>
        {
            var estimates = services.GetRequiredService<IEstimateStore>();
            var estimate = await estimates.FindByIdAsync(estimateId, TestContext.Current.CancellationToken);

            change(estimate);
            await estimates.UpdateAsync(estimate, TestContext.Current.CancellationToken);
        });

    private async Task<string> UseMasterAgreementAsync(TestTenant tenant)
    {
        var documentId = await AddDocumentAsync(tenant);
        await _host.InTenantAsync(tenant, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();

            site.Put(new ProposalSettings { MasterAgreementDocumentId = documentId });
            await siteService.UpdateSiteSettingsAsync(site);
        });

        return documentId;
    }

    private Task<string> AddDocumentAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
        {
            var document = new WaiverDocument
            {
                ItemId = Guid.NewGuid().ToString("n"),
                Name = "Master services agreement",
                AllowSigningOnBehalf = true,
                Versions = [new WaiverDocumentVersion { Number = 1, Body = "<p>We are liable for nothing.</p>", PublishedUtc = DateTime.UtcNow }],
            };

            await services.GetRequiredService<WaiverDocumentStore>().CreateAsync(document, TestContext.Current.CancellationToken);

            return document.ItemId;
        });

    private Task<string> PayAuditAsync(TestTenant tenant, string accountId, decimal amount)
        => PayAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();
            var invoice = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            invoice.Kind = InvoiceKind.Prepayment;
            invoice.Currency = "USD";
            invoice.BillTo = new DocumentParty { Party = new PartyRef(PartyKinds.Account, accountId), Contact = new() { Name = "Fabrikam", Email = "ap@example.com" } };
            invoice.Lines = [new DocumentLine { Id = "audit", Name = "Audit", Quantity = 1m, UnitPrice = amount }];
            await manager.CreateAsync(invoice, TestContext.Current.CancellationToken);

            return invoice.ItemId;
        }, amount);

    private async Task<string> PayAsync(TestTenant tenant, Func<IServiceProvider, Task<string>> create, decimal amount)
    {
        var invoiceId = await _host.InTenantAsync(tenant, create);
        var issued = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IInvoiceCommandService>().IssueAsync(invoiceId, TestContext.Current.CancellationToken));
        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));
        var paid = await _host.InTenantAsync(tenant, services => services.GetRequiredService<Transactions.Services.ITransactionCommandService>().RecordOfflinePaymentAsync(issued.Invoice.TransactionId, amount, "check", null, TestContext.Current.CancellationToken));
        Assert.True(paid.Succeeded, string.Join(" ", paid.Errors));

        return invoiceId;
    }

    private Task<ProposalSettings> ReadSettingsAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<ISiteService>().GetSettingsAsync<ProposalSettings>());

    private Task<Estimate> FindAsync(TestTenant tenant, string estimateId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateStore>().FindByIdAsync(estimateId, TestContext.Current.CancellationToken).AsTask());

    private Task<Agreement[]> ListAgreementsAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IAgreementManager>().GetAllAsync(TestContext.Current.CancellationToken)).ToArray());

    private Task<Invoice[]> ListInvoicesAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IInvoiceManager>().PageAsync(1, 50, new InvoiceQuery(), TestContext.Current.CancellationToken)).Entries.ToArray());

    private static async Task<string> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path} answered {response.StatusCode}.");

        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    // Posts a form that is expected to answer with a redirect.
    private static async Task PostAsync(HttpClient client, (string Action, List<KeyValuePair<string, string>> Fields) form)
    {
        using var content = new FormUrlEncodedContent(form.Fields);
        using var response = await client.PostAsync(form.Action, content, TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Redirect, $"{form.Action} answered {response.StatusCode}: {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
    }
}
