using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.FollowUps;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Managements.Quotes;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PersonalData;
using CrestApps.OrchardCore.Proposals;
using CrestApps.OrchardCore.Proposals.FollowUps;
using CrestApps.OrchardCore.Proposals.Models;
using CrestApps.OrchardCore.Proposals.Services;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Users;
using CrestApps.OrchardCore.Waivers.Core.Services;
using CrestApps.OrchardCore.Waivers.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Entities;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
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
        var signed = Assert.Single((await FindAsync(tenant, estimateId)).GetProposalOffer().Charges);
        Assert.Equal(new[] { 500m, signed.First }.Order(), invoices.Select(invoice => invoice.Totals.Total).Order());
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
    public async Task WhereItIsAnotherDayThanInUtc_TheAgreementRunsInTheSitesTimeZone_FromTheDayItWasSigned()
    {
        // Arrange: a site where the day is never that of UTC now, as in New York every evening.
        var zone = DateTime.UtcNow.Hour < 12 ? "Etc/GMT+12" : "Etc/GMT-14";
        var tenant = await CreateTenantAsync();
        await _host.InTenantAsync(tenant, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.TimeZoneId = zone;
            await siteService.UpdateSiteSettingsAsync(site);
        });
        var today = await TodayAsync(tenant);
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant));
        await SendAsync(tenant, estimateId);

        // Act: nobody is signed in when the client signs.
        await SignAsync(tenant, estimateId);
        var result = await ConvertAsync(tenant, estimateId);

        // Assert
        Assert.True(result.IsConverted, result.Error);
        Assert.NotEqual(DateOnly.FromDateTime(DateTime.UtcNow), today);
        var agreement = Assert.Single(await ListAgreementsAsync(tenant));
        Assert.Equal((zone, today, today.AddMonths(12).AddDays(-1)), (agreement.TimeZoneId, agreement.StartDate, agreement.EndDate.Value));
    }

    [Fact]
    public async Task ASignedProposalThatCanNotBecomeItsAgreement_IsClosedByStaff_WithAReason()
    {
        // Arrange: signed, and the master agreement never is.
        var tenant = await CreateTenantAsync();
        await UseMasterAgreementAsync(tenant);
        var accountId = await CreateAccountAsync(tenant);
        var auditId = await PayAuditAsync(tenant, accountId, 200m);
        var estimateId = await CreateProposalAsync(tenant, accountId);
        await SendAsync(tenant, estimateId);
        await GetPageAsync(tenant, estimateId);
        var signing = (await FindAsync(tenant, estimateId)).GetProposalSigning();
        await SignRequestAsync(tenant, signing.RequestId);
        await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateUserAsync(services, "clerk", "Clerk"));
        await _host.InTenantAsync(tenant, async services =>
        {
            var role = new Role { RoleName = "Clerk" };
            role.RoleClaims.Add(new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = "AccessAdminPanel" });
            role.RoleClaims.Add(new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = InvoicingPermissions.ManageEstimates.Name });
            Assert.True((await services.GetRequiredService<RoleManager<IRole>>().CreateAsync(role)).Succeeded);
        });
        using var clerk = await _host.Host.CreateClientAsync(tenant.BaseAddress, "clerk", cancellationToken: TestContext.Current.CancellationToken);
        using var admin = await _host.CreateAdminClientAsync(tenant);
        var detail = $"Admin/estimates/Detail/{estimateId}";

        // Act 1: someone who may not manage agreements, and an administrator without a reason.
        var clerkPage = await GetAsync(clerk, detail);
        using (var refused = await clerk.PostAsync($"Admin/proposals/close/{estimateId}", new FormUrlEncodedContent([new("__RequestVerificationToken", OrchardTestHost.AntiforgeryToken(clerkPage)), new("reason", "Because")]), TestContext.Current.CancellationToken))
        {
            Assert.NotEqual(HttpStatusCode.OK, refused.StatusCode);
        }

        var form = TestForm.Read(await GetAsync(admin, detail), "/proposals/close/");
        await PostAsync(admin, form);
        var open = await FindAsync(tenant, estimateId);

        // Act 2: with a reason, twice.
        (string, List<KeyValuePair<string, string>>) filled = (form.Action, [.. form.Fields.Where(field => field.Key != "reason"), new("reason", "The master agreement was never signed.")]);
        await PostAsync(admin, filled);
        await PostAsync(admin, filled);
        await ConvertAsync(tenant, estimateId);

        // Assert
        Assert.DoesNotContain("data-proposal-close", clerkPage, StringComparison.Ordinal);
        Assert.Null(open.GetProposalConversion().ClosedUtc);
        var estimate = await FindAsync(tenant, estimateId);
        var conversion = estimate.GetProposalConversion();
        Assert.Equal((EstimateStatus.Canceled, "The master agreement was never signed.", true), (estimate.Status, conversion.ClosedReason, conversion.IsDone()));
        Assert.NotNull(conversion.ClosedByUserId);
        Assert.Contains(estimate.History, entry => entry.Message?.Contains("never signed", StringComparison.Ordinal) == true);
        Assert.Empty(await ListAgreementsAsync(tenant));
        Assert.Equal(auditId, Assert.Single(await ListInvoicesAsync(tenant)).ItemId);

        // Assert: the signature stays, and the master agreement can't be signed for nothing.
        var (proposal, waiver) = await _host.InTenantAsync(tenant, async services =>
        {
            var requests = services.GetRequiredService<ISignatureRequestService>();

            return (await requests.FindAsync(signing.RequestId, TestContext.Current.CancellationToken), await requests.FindAsync(signing.WaiverRequestId, TestContext.Current.CancellationToken));
        });
        Assert.Equal(SignatureRequestStatus.Signed, proposal.Status);
        Assert.NotEqual(SignatureRequestStatus.Pending, waiver.Status);

        // Assert: the client reads it and still has their copy; the payment is free for the next proposal.
        var page = await GetPageAsync(tenant, estimateId);
        Assert.Contains("data-proposal-page=\"Closed\"", page, StringComparison.Ordinal);
        Assert.Contains("data-signed-copy", page, StringComparison.Ordinal);
        Assert.Contains("data-proposal-closed", await GetAsync(admin, detail), StringComparison.Ordinal);
        var next = await CreateProposalAsync(tenant, accountId);
        await SendAsync(tenant, next);
        Assert.Equal(auditId, Assert.Single((await FindAsync(tenant, next)).PrepaymentCredits).InvoiceId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(AgreementStatus.Paused)]
    [InlineData(AgreementStatus.Canceled)]
    public async Task AnAgreementThatStaffTookOutOfForce_BeforeItsBillingStarted_DoesNotHoldUpTheRest(AgreementStatus? status)
    {
        // Arrange: signed, and the conversion stopped right after it made the agreement. Someone then changed that.
        var tenant = await CreateTenantAsync();
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant));
        await SendAsync(tenant, estimateId);
        await GetPageAsync(tenant, estimateId);
        await using (await HoldAsync(tenant, estimateId))
        {
            await SignRequestAsync(tenant, (await FindAsync(tenant, estimateId)).GetProposalSigning().RequestId);
        }

        var offer = (await FindAsync(tenant, estimateId)).GetProposalOffer();

        if (status is not null)
        {
            await _host.InTenantAsync(tenant, async services =>
            {
                var agreement = ProposalAgreements.Read(offer, DateOnly.FromDateTime(DateTime.UtcNow), DateTime.UtcNow);
                agreement.Status = status.Value;
                await services.GetRequiredService<IAgreementManager>().CreateAsync(agreement, TestContext.Current.CancellationToken);
            });
        }
        else
        {
            Assert.True((await ConvertAsync(tenant, estimateId)).IsConverted);
            await ChangeAsync(tenant, estimateId, estimate =>
            {
                var conversion = estimate.GetProposalConversion();
                (conversion.ConvertedUtc, conversion.AnnouncedUtc, conversion.InvoiceId) = (null, null, null);
                estimate.Put(conversion);
            });
            await DeleteAgreementAsync(tenant, offer.AgreementId);
        }

        // Act
        var result = await ConvertAsync(tenant, estimateId);

        // Assert: finished, with its invoice, and the proposal says why nothing is billed each month.
        Assert.True(result.IsConverted, result.Error);
        var stored = (await FindAsync(tenant, estimateId)).GetProposalConversion();
        Assert.True(stored.IsDone());
        Assert.NotNull(stored.InvoiceId);
        Assert.Equal(status is null ? [] : new[] { status.Value }, (await ListAgreementsAsync(tenant)).Select(agreement => agreement.Status));
        using var admin = await _host.CreateAdminClientAsync(tenant);
        Assert.Contains("data-proposal-agreement-problem", await GetAsync(admin, $"Admin/estimates/Detail/{estimateId}"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASignedProposalThatOnlyMadeAnInvoice_CanBeClosed_OnceThatInvoiceIsGone(bool isVoided)
    {
        // Arrange: accepted, which made a draft invoice, and stopped before the agreement was made.
        var tenant = await CreateTenantAsync();
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant));
        await SendAsync(tenant, estimateId);
        await SignAsync(tenant, estimateId);
        await DeleteAgreementAsync(tenant, (await FindAsync(tenant, estimateId)).GetProposalOffer().AgreementId);
        await ChangeAsync(tenant, estimateId, estimate =>
        {
            var conversion = estimate.GetProposalConversion();
            (conversion.ConvertedUtc, conversion.AnnouncedUtc, conversion.AgreementId, conversion.InvoiceId) = (null, null, null, null);
            conversion.NextAttemptUtc = DateTime.UtcNow.AddHours(1);
            estimate.Put(conversion);
            estimate.Conversions.Clear();
        });
        var invoiceId = Assert.Single((await FindAsync(tenant, estimateId)).InvoiceIds);

        // Act
        var refused = await CloseAsync(tenant, estimateId);
        await _host.InTenantAsync(tenant, async services =>
        {
            if (isVoided)
            {
                var commands = services.GetRequiredService<IInvoiceCommandService>();
                Assert.True((await commands.IssueAsync(invoiceId, TestContext.Current.CancellationToken)).Succeeded);
                Assert.True((await commands.VoidAsync(invoiceId, "Not wanted", TestContext.Current.CancellationToken)).Succeeded);
            }
            else
            {
                var manager = services.GetRequiredService<IInvoiceManager>();
                await manager.DeleteAsync(await manager.FindByIdAsync(invoiceId, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
            }
        });
        using var admin = await _host.CreateAdminClientAsync(tenant);
        var page = await GetAsync(admin, $"Admin/estimates/Detail/{estimateId}");
        var closed = await CloseAsync(tenant, estimateId);

        // Assert
        Assert.Contains("invoice", refused.Error, StringComparison.Ordinal);
        Assert.Contains("data-proposal-close", page, StringComparison.Ordinal);
        Assert.True(closed.Error is null, closed.Error);
        Assert.Equal(EstimateStatus.Canceled, (await FindAsync(tenant, estimateId)).Status);
        Assert.Empty(await ListAgreementsAsync(tenant));
    }

    [Fact]
    public async Task APaymentIsPromisedByOneProposalOnly_AlsoWhenItIsOldOrAccepted_OrBothAreSentAtOnce()
    {
        // Arrange: a payment of 200, and three proposals to the same client.
        var tenant = await CreateTenantAsync();
        var accountId = await CreateAccountAsync(tenant);
        var auditId = await PayAuditAsync(tenant, accountId, 200m);
        var (first, second, third) = (await CreateProposalAsync(tenant, accountId), await CreateProposalAsync(tenant, accountId), await CreateProposalAsync(tenant, accountId));

        // Act 1: a proposal that is being sent, and waits for its own lock, holds the payments meanwhile.
        var isHeld = false;
        Task sending;
        var (locker, locked) = await _host.InTenantAsync(tenant, services => EstimateLocks.TryAcquireAsync(services.GetRequiredService<IDistributedLock>(), first));
        Assert.True(locked);

        await using (locker)
        {
            sending = SendAsync(tenant, first);

            for (var i = 0; i < 80 && !isHeld; i++)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);
                isHeld = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IDistributedLock>().IsLockAcquiredAsync("Invoicing:Prepayments"));
            }
        }

        await sending;

        // Act 2: accepted, and its invoice isn't made yet.
        await ChangeAsync(tenant, first, estimate => estimate.Status = EstimateStatus.Accepted);
        await SendAsync(tenant, second);

        // Act 3: many newer ones are open.
        await ChangeAsync(tenant, first, estimate => estimate.Status = EstimateStatus.Sent);
        await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IEstimateManager>();

            for (var i = 0; i < 200; i++)
            {
                var estimate = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
                estimate.Currency = "USD";
                estimate.Status = EstimateStatus.Sent;
                estimate.BillTo.Party = new PartyRef(PartyKinds.Account, accountId);
                await manager.CreateAsync(estimate, TestContext.Current.CancellationToken);
            }
        });
        await SendAsync(tenant, third);

        // Assert
        Assert.True(isHeld);
        Assert.Equal(auditId, Assert.Single((await FindAsync(tenant, first)).PrepaymentCredits).InvoiceId);
        Assert.Empty((await FindAsync(tenant, second)).PrepaymentCredits ?? []);
        Assert.Empty((await FindAsync(tenant, third)).PrepaymentCredits ?? []);
    }

    [Fact]
    public async Task ASignedProposalWhoseConversionNeverBegan_IsShownAsSigned_AndCanBeClosed()
    {
        // Arrange: signed while the proposal could not be changed, as when the site stops right after the signature.
        var tenant = await CreateTenantAsync();
        await UseMasterAgreementAsync(tenant);
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant));
        await SendAsync(tenant, estimateId);
        await GetPageAsync(tenant, estimateId);
        using var admin = await _host.CreateAdminClientAsync(tenant);
        var unsigned = await GetAsync(admin, $"Admin/estimates/Detail/{estimateId}");
        var refused = await CloseAsync(tenant, estimateId);

        await using (await HoldAsync(tenant, estimateId))
        {
            await SignRequestAsync(tenant, (await FindAsync(tenant, estimateId)).GetProposalSigning().RequestId);
        }

        var begun = (await FindAsync(tenant, estimateId)).GetProposalConversion();

        // Act
        var signed = await GetAsync(admin, $"Admin/estimates/Detail/{estimateId}");
        var closed = await CloseAsync(tenant, estimateId);

        // Assert
        Assert.NotNull(refused.Error);
        Assert.DoesNotContain("data-proposal-close", unsigned, StringComparison.Ordinal);
        Assert.Null(begun);
        Assert.Contains("data-proposal-problem", signed, StringComparison.Ordinal);
        Assert.Contains("data-proposal-close", signed, StringComparison.Ordinal);

        // Assert: nothing is offered that would be refused, or that goes around the signature.
        AssertOffers(unsigned, estimateId, canClose: true);
        AssertOffers(signed, estimateId, canClose: false);
        Assert.True(closed.Error is null, closed.Error);
        Assert.Equal(EstimateStatus.Canceled, (await FindAsync(tenant, estimateId)).Status);
    }

    [Fact]
    public async Task ADraftThatIsOpenedAndSavedUnchanged_KeepsItsLinesAndTotals()
    {
        // Arrange: setup once, support each quarter, and a revision of it.
        var tenant = await CreateTenantAsync();
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant), (estimate, _) => estimate.Lines[2].EstimateOptions.Recurrence.Frequency = EstimateRecurringFrequency.Quarter);
        using var admin = await _host.CreateAdminClientAsync(tenant);

        // Act
        var page = await SaveDraftAsync(admin, estimateId);
        var saved = await FindAsync(tenant, estimateId);
        await SendAsync(tenant, estimateId);
        var revision = (await _host.InTenantAsync(tenant, services => services.GetRequiredService<IEstimateCommandService>().ReviseAsync(estimateId, TestContext.Current.CancellationToken))).Revision;
        var stored = await FindAsync(tenant, revision.ItemId);

        // Assert: a line that is billed once says nothing about months, nor does a heading.
        var rows = page.Split("data-line-row").Skip(1).ToArray();
        Assert.Equal([true, true, false], rows.Take(3).Select(row => row[row.IndexOf("data-line-for-kinds=\"Recurring\"", StringComparison.Ordinal)..].Split('>')[0].Contains("hidden", StringComparison.Ordinal)));
        Assert.DoesNotMatch("class=\"[^\"]*d-flex[^\"]*\"[^>]*data-line-for-kinds", page);

        foreach (var estimate in new[] { saved, stored })
        {
            Assert.Equal([DocumentLineKind.Item, DocumentLineKind.Section, DocumentLineKind.Recurring], estimate.Lines.Select(line => line.Kind));
            Assert.Equal([null, null, EstimateRecurringFrequency.Quarter], estimate.Lines.Select(line => line.EstimateOptions?.Recurrence?.Frequency));
            Assert.Equal((500m, EstimateRecurringFrequency.Quarter, 750m), (estimate.Totals.Total, estimate.RecurringTotals[0].Frequency, estimate.RecurringTotals[0].Total));
        }
    }

    [Theory]
    [InlineData(-1, AgreementCollectionMode.AutoPay, false)]
    [InlineData(0, AgreementCollectionMode.AutoPay, true)]
    [InlineData(-1, AgreementCollectionMode.Manual, true)]
    public async Task AStartBeforeToday_ThatIsChargedAutomatically_NeedsThePermissionToIssueInvoices(int days, AgreementCollectionMode mode, bool sends)
    {
        // Arrange: the site charges agreements as given, and someone who may do everything but issue invoices types the day.
        var tenant = await CreateTenantAsync();
        await _host.InTenantAsync(tenant, async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var site = await siteService.LoadSiteSettingsAsync();
            site.Put(new AgreementBillingSettings { DefaultCollectionMode = mode });
            await siteService.UpdateSiteSettingsAsync(site);

            var role = new Role { RoleName = "Seller" };
            role.RoleClaims.Add(new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = "AccessAdminPanel" });
            role.RoleClaims.Add(new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = InvoicingPermissions.ManageEstimates.Name });
            role.RoleClaims.Add(new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = AgreementsPermissions.ManageAgreements.Name });
            Assert.True((await services.GetRequiredService<RoleManager<IRole>>().CreateAsync(role)).Succeeded);
        });
        await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateUserAsync(services, "seller", "Seller"));
        using var seller = await _host.Host.CreateClientAsync(tenant.BaseAddress, "seller", cancellationToken: TestContext.Current.CancellationToken);
        var start = (await TodayAsync(tenant)).AddDays(days);
        var accountId = await CreateAccountAsync(tenant);
        var typedId = await CreateProposalAsync(tenant, accountId);
        var writtenId = await CreateProposalAsync(tenant, accountId, (_, terms) => terms.StartDate = start);

        // Act: typed in the editor, and sent as someone else wrote it.
        var page = await SaveDraftAsync(seller, typedId, new KeyValuePair<string, string>("ProposalTerms.StartDate", start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        var token = OrchardTestHost.AntiforgeryToken(await GetAsync(seller, $"Admin/estimates/Detail/{writtenId}"));
        await PostAsync(seller, ($"Admin/estimates/Send/{writtenId}", [new("__RequestVerificationToken", token)]));
        var answer = await GetAsync(seller, $"Admin/estimates/Detail/{writtenId}");

        // Assert
        Assert.Equal((sends ? start : null, sends ? EstimateStatus.Sent : EstimateStatus.Draft), ((await FindAsync(tenant, typedId)).GetProposalTerms().StartDate, (await FindAsync(tenant, writtenId)).Status));

        if (!sends)
        {
            Assert.Matches("data-valmsg-for=\"ProposalTerms.StartDate\"[^>]*>[^<]*You need permission to issue invoices", page);
            Assert.Contains("You need permission to issue invoices", answer, StringComparison.Ordinal);

            // Whoever may issue invoices sends it.
            await SendAsync(tenant, writtenId);
        }
    }

    [Fact]
    public async Task AStartThatPassedBeforeTheClientSigned_IsConvertedAsAgreed()
    {
        // Arrange: it is charged automatically from a day that is over by the time the client signs.
        var tenant = await CreateTenantAsync();
        var today = await TodayAsync(tenant);
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant), (_, terms) => (terms.StartDate, terms.CollectionMode) = (today.AddDays(-3), AgreementCollectionMode.AutoPay));
        await SendAsync(tenant, estimateId);

        // Act: nobody is signed in when it is converted.
        await SignAsync(tenant, estimateId);
        var result = await ConvertAsync(tenant, estimateId);

        // Assert
        Assert.True(result.IsConverted, result.Error);
        Assert.Equal((AgreementStatus.Active, today.AddDays(-3)), Assert.Single(await ListAgreementsAsync(tenant)) is { } agreement ? (agreement.Status, agreement.StartDate) : default);
    }

    [Fact]
    public async Task ClosedAndConvertedAtOnce_OnlyOneOfThemHappens()
    {
        // Arrange: signed, waiting for the master agreement, which is signed the moment staff give up on it.
        var tenant = await CreateTenantAsync();
        await UseMasterAgreementAsync(tenant);
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant));
        await SendAsync(tenant, estimateId);
        await GetPageAsync(tenant, estimateId);
        var signing = (await FindAsync(tenant, estimateId)).GetProposalSigning();
        await SignRequestAsync(tenant, signing.RequestId);

        // Act
        await Task.WhenAll(
            SignRequestAsync(tenant, signing.WaiverRequestId),
            CloseAsync(tenant, estimateId),
            ConvertAsync(tenant, estimateId));
        await ConvertAsync(tenant, estimateId);
        var late = await CloseAsync(tenant, estimateId);

        // Assert
        var conversion = (await FindAsync(tenant, estimateId)).GetProposalConversion();
        Assert.NotEqual(conversion.ConvertedUtc is null, conversion.ClosedUtc is null);
        Assert.Equal(conversion.ConvertedUtc is null ? 0 : 1, (await ListAgreementsAsync(tenant)).Length);
        Assert.Equal(conversion.ConvertedUtc is null ? 0 : 2, (await ListInvoicesAsync(tenant)).Length);
        Assert.Equal(conversion.ConvertedUtc is null, late.Error is null);

        // Assert: what became an agreement doesn't offer to close it.
        if (conversion.ConvertedUtc is not null)
        {
            using var admin = await _host.CreateAdminClientAsync(tenant);
            Assert.DoesNotContain("data-proposal-close", await GetAsync(admin, $"Admin/estimates/Detail/{estimateId}"), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task TheClientIsTold_WhenWhatTheySignedIsClosed()
    {
        // Arrange
        var tenant = await CreateTenantAsync();
        await UseMasterAgreementAsync(tenant);
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant));
        await SendAsync(tenant, estimateId);
        await GetPageAsync(tenant, estimateId);
        await SignRequestAsync(tenant, (await FindAsync(tenant, estimateId)).GetProposalSigning().RequestId);
        await CloseAsync(tenant, estimateId, "We <can't> start in time.");
        var sender = new RecordingSender();

        // Act
        await _host.InTenantAsync(tenant, async services => await ActivatorUtilities.CreateInstance<ProposalClosedEmail>(services, sender)
            .SendAsync(await services.GetRequiredService<IEstimateStore>().FindByIdAsync(estimateId, TestContext.Current.CancellationToken)));

        // Assert
        var (email, content) = Assert.Single(sender.Sent);
        Assert.Equal((ProposalsConstants.ClosedEmailKind, "pat@example.com"), (email.Kind, email.To));
        Assert.Contains("We <can't> start in time.", content.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("<can", content.Html, StringComparison.Ordinal);
        Assert.Contains("/estimates/view/", content.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AProposalThatCanNotEvenBeBegun_KeepsNoOtherWaiting()
    {
        // Arrange: two signed proposals whose conversion is due; one of them can't be read.
        var tenant = await CreateTenantAsync();
        await UseMasterAgreementAsync(tenant);
        var accountId = await CreateAccountAsync(tenant);
        var broken = await CreateProposalAsync(tenant, accountId);
        var good = await CreateProposalAsync(tenant, accountId);

        foreach (var estimateId in new[] { broken, good })
        {
            await SendAsync(tenant, estimateId);
            await GetPageAsync(tenant, estimateId);
            await SignRequestAsync(tenant, (await FindAsync(tenant, estimateId)).GetProposalSigning().RequestId);
        }

        // The master agreement was signed on its own page, which nobody told the proposals.
        await UseMasterAgreementAsync(tenant, null);
        await ChangeAsync(tenant, good, estimate => MakeDue(estimate, offer => offer.WaiverDocumentId = null));
        await ChangeAsync(tenant, broken, estimate => MakeDue(estimate, offer =>
        {
            offer.AgreementErasedUtc = DateTime.UtcNow;
            offer.AgreementJson = "{broken";
        }));
        var attempts = (await FindAsync(tenant, broken)).GetProposalConversion().Attempts;

        // Act
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IProposalConversionService>().ConvertDueAsync(TestContext.Current.CancellationToken));

        // Assert: the good one was looked at, and the broken one waits its turn.
        var (brokenAfter, goodAfter) = ((await FindAsync(tenant, broken)).GetProposalConversion(), (await FindAsync(tenant, good)).GetProposalConversion());
        Assert.True(goodAfter.NextAttemptUtc > DateTime.UtcNow || goodAfter.IsDone());
        Assert.Equal(attempts + 1, brokenAfter.Attempts);
        Assert.True(brokenAfter.NextAttemptUtc > DateTime.UtcNow);
        Assert.NotNull(brokenAfter.Error);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AfterAPersonIsErased_TheProposalHoldsNothingOfThem_AndASignedOneStillConverts(bool isSigned)
    {
        // Arrange: their name is in the agreement as well.
        var tenant = await CreateTenantAsync();
        await UseMasterAgreementAsync(tenant);
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant), (_, terms) => terms.AgreementName = "Services for Pat Doe");
        await SendAsync(tenant, estimateId);
        await GetPageAsync(tenant, estimateId);
        var signing = (await FindAsync(tenant, estimateId)).GetProposalSigning();

        if (isSigned)
        {
            // Everything is signed, and nothing was made of it yet.
            await using (await HoldAsync(tenant, estimateId))
            {
                await SignRequestAsync(tenant, signing.WaiverRequestId);
                await SignRequestAsync(tenant, signing.RequestId);
            }
        }

        var subject = new PersonalDataSubject(email: "pat@example.com");
        subject.AddName("Pat Doe");

        // Act
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IPersonalDataService>().AnonymizeAsync(subject, "erased", TestContext.Current.CancellationToken));
        var offer = (await FindAsync(tenant, estimateId)).GetProposalOffer();

        // Assert
        Assert.DoesNotContain(offer.Summary ?? [], line => line.Contains("Pat Doe", StringComparison.Ordinal));

        if (!isSigned)
        {
            Assert.Null(offer.AgreementJson);
            Assert.Empty(offer.Summary);
            var request = await _host.InTenantAsync(tenant, services => services.GetRequiredService<ISignatureRequestService>().FindAsync(signing.RequestId, TestContext.Current.CancellationToken));
            Assert.True(request is null || request.Status != SignatureRequestStatus.Pending && request.Signer?.Email != "pat@example.com");

            return;
        }

        Assert.DoesNotContain("Pat Doe", offer.AgreementJson, StringComparison.Ordinal);
        Assert.NotNull(offer.AgreementErasedUtc);

        // Assert: the conversion still makes what they signed.
        var result = await ConvertAsync(tenant, estimateId);
        Assert.True(result.IsConverted, result.Error);
        var agreement = Assert.Single(await ListAgreementsAsync(tenant));
        Assert.Equal((750m, 120m), (agreement.Additions[0].UnitPrice, agreement.Entitlements[0].OverageRate));
        Assert.DoesNotContain("Pat Doe", agreement.Name, StringComparison.Ordinal);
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
        var today = await TodayAsync(tenant);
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
    public async Task ARenewalConvertedInTheBackground_DaysAfterItsStart_IsMade_ThoughNobodyIsSignedIn()
    {
        // Arrange: collected automatically, and ended three days ago; its renewal was signed, and nobody converted it.
        var tenant = await CreateTenantAsync();
        var today = await TodayAsync(tenant);
        var agreementId = await CreateEndingAgreementAsync(tenant, await CreateAccountAsync(tenant), today.AddDays(-3), AgreementCollectionMode.AutoPay);
        var created = await RenewAsync(tenant, agreementId);
        Assert.True(created.Succeeded, string.Join(" ", created.Errors));
        var estimateId = created.Estimate.ItemId;
        await SetSignerAsync(tenant, estimateId);
        await SendAsync(tenant, estimateId);
        await UseMasterAgreementAsync(tenant);
        await GetPageAsync(tenant, estimateId);
        await ChangeAsync(tenant, estimateId, estimate => MakeDue(estimate));

        await using (await HoldAsync(tenant, estimateId))
        {
            // Signed while the proposal can't be changed, so the request that signs converts nothing.
            await SignRequestAsync(tenant, (await FindAsync(tenant, estimateId)).GetProposalSigning().RequestId);
        }

        // Act: as Orchard Core runs a background task, whose user is anonymous.
        await _host.InTenantAsync(tenant, async services =>
        {
            var accessor = services.GetRequiredService<IHttpContextAccessor>();
            var before = accessor.HttpContext;
            accessor.HttpContext = new DefaultHttpContext { RequestServices = services };

            try
            {
                await services.GetRequiredService<IProposalConversionService>().ConvertDueAsync(TestContext.Current.CancellationToken);
            }
            finally
            {
                accessor.HttpContext = before;
            }
        });

        // Assert
        var conversion = (await FindAsync(tenant, estimateId)).GetProposalConversion();
        Assert.True(conversion.ConvertedUtc is not null, conversion.Error);
        var renewal = Assert.Single(await ListAgreementsAsync(tenant), agreement => agreement.ItemId != agreementId);
        Assert.Equal((today.AddDays(-2), AgreementStatus.Active), (renewal.StartDate, renewal.Status));
        Assert.Equal(AgreementCollectionMode.AutoPay, renewal.TryGet<AgreementBillingTerms>(out var billing) ? billing.CollectionMode : null);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AProposalForSomeoneWithoutAnEmailAddress_IsSentAndSigned(bool isQuote)
    {
        // Arrange: staff know the person by name only, and give them the link.
        var tenant = isQuote ? await CreateTenantAsync(OmnichannelConstants.Features.Crm) : await CreateTenantAsync();
        var accountId = await CreateAccountAsync(tenant);
        string estimateId;

        if (isQuote)
        {
            var opportunityId = await OpportunityQuoteTests.CreateOpportunityAsync(_host, tenant, accountId);
            estimateId = await _host.InTenantAsync(tenant, async services =>
            {
                var opportunity = await services.GetRequiredService<IContentManager>().GetAsync(opportunityId, VersionOptions.Latest);

                return (await services.GetRequiredService<OpportunityQuoteService>().CreateQuoteAsync(opportunity, TestContext.Current.CancellationToken)).ItemId;
            });
            await ChangeAsync(tenant, estimateId, estimate => FillIn(estimate, accountId, RemoveAddress));
        }
        else
        {
            estimateId = await CreateProposalAsync(tenant, accountId, RemoveAddress);
        }

        // Act: "Send" without e-mail set up marks it as sent.
        await SendAsync(tenant, estimateId);
        await SignAsync(tenant, estimateId);

        // Assert
        var stored = await FindAsync(tenant, estimateId);
        Assert.Equal(("Pat Doe", null), (stored.GetProposalOffer().Signer.Name, stored.GetProposalOffer().Signer.Email));
        Assert.True(stored.GetProposalConversion().IsDone());

        static void RemoveAddress(Estimate estimate, ProposalTerms terms)
        {
            estimate.BillTo.Contact = new() { Name = "Fabrikam" };
            terms.SignerEmail = null;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ARenewalThatStaffCanceled_WhileItsConversionWasStuck_IsNotMadeAgain(bool isDeleted)
    {
        // Arrange: signed, the renewal saved, and the conversion stopped before the proposal was accepted.
        var tenant = await CreateTenantAsync();
        var today = await TodayAsync(tenant);
        var agreementId = await CreateEndingAgreementAsync(tenant, await CreateAccountAsync(tenant), today.AddDays(10), AgreementCollectionMode.Manual);
        var estimateId = (await RenewAsync(tenant, agreementId)).Estimate.ItemId;
        await SetSignerAsync(tenant, estimateId);
        await SendAsync(tenant, estimateId);
        await GetPageAsync(tenant, estimateId);
        await using (await HoldAsync(tenant, estimateId))
        {
            await SignRequestAsync(tenant, (await FindAsync(tenant, estimateId)).GetProposalSigning().RequestId);
        }

        var offer = (await FindAsync(tenant, estimateId)).GetProposalOffer();
        var renewed = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementRenewalService>()
            .RenewWithAsync(agreementId, ProposalAgreements.Read(offer, today, DateTime.UtcNow), TestContext.Current.CancellationToken));
        Assert.True(renewed.Succeeded, string.Join(" ", renewed.Errors));
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(offer.AgreementId, AgreementAction.Cancel));

        if (isDeleted)
        {
            await DeleteAgreementAsync(tenant, offer.AgreementId);
            await ChangeAsync(tenant, estimateId, estimate => estimate.Put(new ProposalConversion { RequestedUtc = DateTime.UtcNow, NextAttemptUtc = DateTime.UtcNow, RenewedUtc = DateTime.UtcNow }));
        }

        // Act
        var result = await ConvertAsync(tenant, estimateId);

        // Assert: what staff did stands, and the proposal says why nothing is billed.
        Assert.True(result.IsConverted, result.Error);
        Assert.Equal(isDeleted ? [] : new[] { AgreementStatus.Canceled }, (await ListAgreementsAsync(tenant)).Where(agreement => agreement.ItemId == offer.AgreementId).Select(agreement => agreement.Status));
        Assert.NotNull((await FindAsync(tenant, estimateId)).GetProposalConversion().AgreementProblem);
        Assert.Empty((await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementBillingService>().FindAsync(offer.AgreementId)))?.Charges ?? []);
    }

    [Fact]
    public async Task ARenewalWhoseAgreementWasCanceled_CanBeClosed()
    {
        // Arrange
        var tenant = await CreateTenantAsync();
        var agreementId = await CreateEndingAgreementAsync(tenant, await CreateAccountAsync(tenant), DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10), AgreementCollectionMode.Manual);
        await UseMasterAgreementAsync(tenant);
        var estimateId = (await RenewAsync(tenant, agreementId)).Estimate.ItemId;
        await SetSignerAsync(tenant, estimateId);
        await SendAsync(tenant, estimateId);
        await GetPageAsync(tenant, estimateId);
        var signing = (await FindAsync(tenant, estimateId)).GetProposalSigning();
        await SignRequestAsync(tenant, signing.RequestId);
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(agreementId, AgreementAction.Cancel));
        await SignRequestAsync(tenant, signing.WaiverRequestId);

        // Act
        var stuck = await ConvertAsync(tenant, estimateId);
        var closed = await CloseAsync(tenant, estimateId);

        // Assert
        Assert.NotNull(stuck.Error);
        Assert.True(closed.Error is null, closed.Error);
        Assert.Equal(agreementId, Assert.Single(await ListAgreementsAsync(tenant)).ItemId);
        Assert.Equal(EstimateStatus.Canceled, (await FindAsync(tenant, estimateId)).Status);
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
    public async Task OnceTheProposalIsSigned_TheReminderIsForTheMasterAgreement_AndStopsWithIt()
    {
        // Arrange
        var tenant = await CreateTenantAsync(FollowUpsConstants.Features.FollowUps);
        await UseMasterAgreementAsync(tenant);
        var estimateId = await CreateProposalAsync(tenant, await CreateAccountAsync(tenant));
        await SendAsync(tenant, estimateId);
        await GetPageAsync(tenant, estimateId);
        var signing = (await FindAsync(tenant, estimateId)).GetProposalSigning();
        var followUp = Assert.Single(await ListFollowUpsAsync(tenant, estimateId));

        // Act: a reminder before anything is signed, with the proposal signed, and with both.
        var unsigned = await RemindAsync(tenant, followUp);
        await SignRequestAsync(tenant, signing.RequestId);
        var waiting = await RemindAsync(tenant, followUp);
        await SignRequestAsync(tenant, signing.WaiverRequestId);
        var done = await RemindAsync(tenant, followUp);

        // Assert
        Assert.Contains("Proposal", unsigned.Content.Subject, StringComparison.Ordinal);
        Assert.Contains("is waiting for your signature", unsigned.Content.Text, StringComparison.Ordinal);
        Assert.Contains("Master services agreement", waiting.Content.Subject, StringComparison.Ordinal);
        Assert.DoesNotContain("is waiting for your signature", waiting.Content.Text, StringComparison.Ordinal);
        Assert.Null(done.Content);
        Assert.Equal(FollowUpState.Canceled, Assert.Single(await ListFollowUpsAsync(tenant, estimateId)).State);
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

    private async Task<(FollowUpStepResult Result, TemplatedEmailContent Content)> RemindAsync(TestTenant tenant, FollowUp followUp)
    {
        var sender = new RecordingSender();
        var result = await _host.InTenantAsync(tenant, services => ActivatorUtilities.CreateInstance<ProposalFollowUpHandler>(services, sender)
            .SendAsync(new FollowUpStepContext { FollowUp = followUp, Step = followUp.Steps[0] }, TestContext.Current.CancellationToken));

        return (result, sender.Sent.FirstOrDefault().Content);
    }

    private Task DeleteAgreementAsync(TestTenant tenant, string agreementId)
        => _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            await manager.DeleteAsync(await manager.FindByIdAsync(agreementId, TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);
        });

    // Keeps the conversion of a proposal waiting, as another request that changes it does.
    private Task<IAsyncDisposable> HoldAsync(TestTenant tenant, string estimateId)
        => _host.InTenantAsync(tenant, async services =>
        {
            var (locker, locked) = await services.GetRequiredService<IDistributedLock>().TryAcquireLockAsync("Proposals:Convert:" + estimateId, TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(2));
            Assert.True(locked);

            return (IAsyncDisposable)locker;
        });

    private static void MakeDue(Estimate estimate, Action<ProposalOffer> change = null)
    {
        var (conversion, offer) = (estimate.GetProposalConversion() ?? new ProposalConversion { RequestedUtc = DateTime.UtcNow.AddDays(-3) }, estimate.GetProposalOffer());
        conversion.NextAttemptUtc = DateTime.UtcNow.AddMinutes(-1);
        estimate.Put(conversion);
        change?.Invoke(offer);
        estimate.Put(offer);
    }

    private Task<ProposalConversionResult> CloseAsync(TestTenant tenant, string estimateId, string reason = "The client changed their mind.")
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IProposalConversionService>().CloseAsync(estimateId, reason, "staff-1", TestContext.Current.CancellationToken));

    private Task SetSignerAsync(TestTenant tenant, string estimateId)
        => ChangeAsync(tenant, estimateId, estimate =>
        {
            var terms = estimate.GetProposalTerms();
            terms.SignerName = "Pat Doe";
            terms.SignerEmail = "pat@example.com";
            estimate.Put(terms);
        });

    private async Task<string> CreateEndingAgreementAsync(TestTenant tenant, string accountId, DateOnly end, AgreementCollectionMode mode)
    {
        var agreementId = await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);

            agreement.Name = "Managed services";
            agreement.AccountId = accountId;
            agreement.Currency = "USD";
            agreement.TimeZoneId = "UTC";
            agreement.Status = AgreementStatus.Active;
            agreement.EndDate = end;
            agreement.StartDate = end.AddDays(1).AddMonths(-12);
            agreement.RenewalPolicy = new AgreementRenewalPolicy { ByProposal = true };
            agreement.Additions = [new AgreementAddition { Id = "support", Description = "Support", Quantity = 1m, UnitPrice = 300m, ProRata = AdditionProRata.Daily }];
            agreement.Put(new AgreementBillingTerms { CollectionMode = mode, CollectionAccountId = accountId });
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement.ItemId;
        });
        await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementBillingService>().StartAsync(agreementId));

        return agreementId;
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

    // The site's day: on a machine in another time zone, or late in the day, it isn't that of UTC.
    private Task<DateOnly> TodayAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, services => SiteDates.GetTodayAsync(services.GetRequiredService<ISiteService>(), services.GetRequiredService<IClock>()));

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

            FillIn(estimate, accountId, change);
            await manager.CreateAsync(estimate, TestContext.Current.CancellationToken);

            return estimate.ItemId;
        });

    private static void FillIn(Estimate estimate, string accountId, Action<Estimate, ProposalTerms> change)
    {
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
    }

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
        => await UseMasterAgreementAsync(tenant, await AddDocumentAsync(tenant));

    private async Task<string> UseMasterAgreementAsync(TestTenant tenant, string documentId)
    {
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
    // Saves a draft as its editor draws it, with other values for some fields.
    private static async Task<string> SaveDraftAsync(HttpClient client, string estimateId, params KeyValuePair<string, string>[] changes)
    {
        // The editor's form has no action: a browser posts it to the page's own address.
        var path = $"Admin/estimates/Edit/{estimateId}";
        var page = await GetAsync(client, path);
        var (action, fields) = TestForm.Read(page.Replace("<form method=\"post\" class=\"no-multisubmit\">", $"<form method=\"post\" action=\"{path}\">", StringComparison.Ordinal), "/estimates/edit/");
        using var content = new FormUrlEncodedContent([.. fields.Where(field => changes.All(change => change.Key != field.Key)), .. changes]);
        using var response = await client.PostAsync(action, content, TestContext.Current.CancellationToken);

        Assert.True(changes.Length > 0 || response.StatusCode == HttpStatusCode.Redirect, $"{action} answered {response.StatusCode}.");

        return changes.Length == 0 ? page : await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    private static void AssertOffers(string page, string estimateId, bool canClose)
    {
        string[] around = ["Accept", "Convert", "Progress"];
        string[] closing = ["Decline", "Revise", "Cancel"];

        Assert.All(around, action => Assert.DoesNotContain($"/estimates/{action}/{estimateId}", page, StringComparison.OrdinalIgnoreCase));
        Assert.All(closing, action => Assert.Equal(canClose, page.Contains($"/estimates/{action}/{estimateId}", StringComparison.OrdinalIgnoreCase)));
    }

    private static async Task PostAsync(HttpClient client, (string Action, List<KeyValuePair<string, string>> Fields) form)
    {
        using var content = new FormUrlEncodedContent(form.Fields);
        using var response = await client.PostAsync(form.Action, content, TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Redirect, $"{form.Action} answered {response.StatusCode}: {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
    }

    // Keeps the e-mails instead of sending them.
    private sealed class RecordingSender : ITemplatedEmailSender
    {
        public List<(TemplatedEmail Email, TemplatedEmailContent Content)> Sent { get; } = [];

        public bool CanSend => true;

        public async Task<bool> SendAsync(TemplatedEmail email, Func<CancellationToken, Task<TemplatedEmailContent>> buildAsync, CancellationToken cancellationToken = default)
        {
            Sent.Add((email, await buildAsync(cancellationToken)));

            return true;
        }
    }
}
