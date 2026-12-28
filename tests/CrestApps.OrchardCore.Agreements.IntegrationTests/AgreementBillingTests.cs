using System.Globalization;
using System.Net;
using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Agreements.Deployments;
using CrestApps.OrchardCore.Agreements.Invoicing;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Deployment;
using OrchardCore.Deployment.Services;
using OrchardCore.Recipes.Models;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;
using OrchardCore.Settings.Deployment;

namespace CrestApps.OrchardCore.Agreements.IntegrationTests;

/// <summary>
/// Agreements billed on a real tenant, with real accounts, invoices, plans, transactions and the test payment provider:
/// collected automatically or by hand, with the overage of closed periods, from the editor and from recipes.
/// </summary>
[Collection(AgreementsCollection.Name)]
public sealed class AgreementBillingTests
{
    private static readonly string[] _features =
    [
        UsersConstants.Feature.Account,
        AccountsConstants.MembersFeature,
        CheckoutConstants.Features.TestProvider,
        AgreementInvoicingConstants.Features.Area,
    ];

    private readonly AgreementsTestHost _host;

    // 4 x 3 x 5 x 7 x 29 x 31: every part of it by the days of a month of 28 to 31 days is a whole amount.
    private const decimal PriceThatProratesToWholeAmounts = 377_580m;

    public AgreementBillingTests(AgreementsTestHost host)
    {
        _host = host;
    }

    [Fact]
    public async Task CollectedAutomatically_TheFirstInvoiceIsIssuedAndCharged_Once()
    {
        // Arrange: an account that keeps a card.
        var tenant = await _host.CreateTenantAsync(_features);
        var accountId = await CreateAccountAsync(tenant);
        await KeepCardAsync(tenant, accountId);

        // Act: activated, then brought up to date again.
        var id = await CreateAgreementAsync(tenant, accountId, AgreementCollectionMode.AutoPay);
        var activated = await _host.InTenantAsync(tenant, async services =>
        {
            SignIn(services);

            return await services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(id, AgreementAction.Activate, TestContext.Current.CancellationToken);
        });
        Assert.True(activated.Succeeded, string.Join(" ", activated.Errors));
        await BillAsync(tenant, id);
        await BillAsync(tenant, id);

        // Assert
        var invoice = Assert.Single(await ListInvoicesAsync(tenant));
        Assert.Equal(new PartyRef(PartyKinds.Account, accountId), invoice.BillTo.Party);
        Assert.Equal((InvoiceStatus.Open, InvoiceSettlement.Paid, 300m), (invoice.Status, invoice.Settlement, invoice.Totals.Total));

        var record = await FindAsync(tenant, id);
        var plan = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(Assert.Single(record.Plans).Value, TestContext.Current.CancellationToken).AsTask());
        Assert.Equal((RecurringPlanMode.IssueAndCharge, RecurringPlanStatus.Active), (plan.Mode, plan.Status));
        Assert.Equal(new PartyRef(PartyKinds.Account, accountId), plan.BillTo.Party);
        Assert.Null(record.PaymentSetupMissingSinceUtc);
    }

    [Fact]
    public async Task CollectedByHand_TheInvoiceIsIssued_NotCharged_AndAClosedPeriodsOverageIsBilledOnce()
    {
        // Arrange: the account keeps a card, which nothing may touch.
        var tenant = await _host.CreateTenantAsync(_features);
        var accountId = await CreateAccountAsync(tenant);
        await KeepCardAsync(tenant, accountId);
        var id = await CreateAgreementAsync(tenant, accountId, AgreementCollectionMode.Manual, AgreementStatus.Active);
        await BillAsync(tenant, id);

        // Act: last month closed 30 minutes over its hours, at 120 an hour; two runs at once, then another.
        await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.FindByIdAsync(id, TestContext.Current.CancellationToken);
            agreement.ClosedPeriods =
            [
                new AgreementClosedPeriod
                {
                    Id = $"{id}:h:{agreement.StartDate:yyyy-MM-dd}",
                    EntitlementId = "h",
                    EntitlementName = "Support hours",
                    Kind = EntitlementKind.Hours,
                    Start = agreement.StartDate,
                    End = agreement.StartDate.AddDays(1),
                    Allowance = 600,
                    Used = 630,
                    Overage = 30,
                    OverageRate = 120m,
                    Currency = "USD",
                    ClosedUtc = DateTime.UtcNow,
                },
            ];
            await manager.UpdateAsync(agreement, cancellationToken: TestContext.Current.CancellationToken);
        });
        await Task.WhenAll(BillAsync(tenant, id), BillAsync(tenant, id));
        await BillAsync(tenant, id);

        // Assert
        var invoices = await ListInvoicesAsync(tenant);
        Assert.Equal([60m, 300m], invoices.Select(invoice => invoice.Totals.Total).Order());
        Assert.All(invoices, invoice => Assert.Equal((InvoiceSettlement.Unpaid, false), (invoice.Settlement, invoice.AutoCharge)));
        Assert.Null(Assert.Single(await _host.InTenantAsync(tenant, services => services.GetRequiredService<ISavedPaymentMethodStore>().ListAsync(new PartyRef(PartyKinds.Account, accountId), TestContext.Current.CancellationToken))).LastChargedUtc);
    }

    [Fact]
    public async Task TheEditor_SetsHowItIsCollected_ShowsWhatIsMissing_AndBillsNow()
    {
        // Arrange: an account without a payment method.
        var tenant = await _host.CreateTenantAsync(_features);
        var accountId = await CreateAccountAsync(tenant);
        var id = await CreateAgreementAsync(tenant, accountId, mode: null, AgreementStatus.Active);
        using var client = await _host.CreateAdminClientAsync(tenant);

        // Act 1: saved as drawn, then as collected automatically.
        var (action, fields) = TestForm.Read(await GetAsync(client, $"Admin/agreements/edit/{id}"), "/agreements/edit/");
        await PostAsync(client, action, fields);
        Assert.False((await ReadAsync(tenant, id)).TryGet<AgreementBillingTerms>(out _));

        (action, fields) = TestForm.Read(await GetAsync(client, $"Admin/agreements/edit/{id}"), "/agreements/edit/");
        fields = [.. fields.Where(field => field.Key != "AgreementBilling.CollectionMode"), new("AgreementBilling.CollectionMode", nameof(AgreementCollectionMode.AutoPay))];
        await PostAsync(client, action, fields);
        Assert.True((await ReadAsync(tenant, id)).TryGet<AgreementBillingTerms>(out var terms));
        Assert.Equal(AgreementCollectionMode.AutoPay, terms.CollectionMode);

        // Act 2: "Bill now".
        await PostAsync(client, $"Admin/agreements/bill/{id}", [new("__RequestVerificationToken", fields.First(field => field.Key == "__RequestVerificationToken").Value)]);
        var missing = await GetAsync(client, $"Admin/agreements/edit/{id}");

        // Assert: the invoice waits, and the page says why and where a payment method is added.
        Assert.Equal(InvoiceSettlement.Unpaid, Assert.Single(await ListInvoicesAsync(tenant)).Settlement);
        Assert.NotNull((await FindAsync(tenant, id)).PaymentSetupMissingSinceUtc);
        Assert.Contains("data-agreement-payment-missing", missing, StringComparison.Ordinal);
        Assert.Contains($"/account/billing/{PartyKinds.Account}/{accountId}/payment-methods", missing, StringComparison.Ordinal);
        Assert.Contains("data-agreement-next-invoice", missing, StringComparison.Ordinal);

        // Act 3: the account keeps one, and the next run charges what is open.
        await KeepCardAsync(tenant, accountId);
        Assert.DoesNotContain("data-agreement-payment-missing", await GetAsync(client, $"Admin/agreements/edit/{id}"), StringComparison.Ordinal);
        await BillAsync(tenant, id);
        await BillAsync(tenant, id);

        // Assert
        Assert.Equal(InvoiceSettlement.Paid, Assert.Single(await ListInvoicesAsync(tenant)).Settlement);
        Assert.Null((await FindAsync(tenant, id)).PaymentSetupMissingSinceUtc);
    }

    [Fact]
    public async Task WhoManagesAgreementsButNotInvoices_SeesNoBilling_BillsNothing_AndLeavesTheCollectionAsItIs()
    {
        // Arrange: an agreement that is billed, and a clerk who may manage agreements only.
        var tenant = await _host.CreateTenantAsync(_features);
        var id = await CreateAgreementAsync(tenant, await CreateAccountAsync(tenant), AgreementCollectionMode.Manual, AgreementStatus.Active);
        await BillAsync(tenant, id);
        await _host.InTenantAsync(tenant, async services =>
        {
            var role = new Role { RoleName = "Clerk" };
            role.RoleClaims.Add(new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = "AccessAdminPanel" });
            role.RoleClaims.Add(new RoleClaim { ClaimType = Permission.ClaimType, ClaimValue = AgreementsPermissions.ManageAgreements.Name });
            Assert.True((await services.GetRequiredService<RoleManager<IRole>>().CreateAsync(role)).Succeeded);
        });

        // The role is saved when its scope ends, so the user is added in a scope of its own.
        await _host.InTenantAsync(tenant, services => OrchardTestHost.CreateUserAsync(services, "clerk", "Clerk"));
        using var admin = await _host.CreateAdminClientAsync(tenant);
        using var clerk = await _host.Host.CreateClientAsync(tenant.BaseAddress, "clerk", cancellationToken: TestContext.Current.CancellationToken);
        var token = OrchardTestHost.AntiforgeryToken(await clerk.GetStringAsync("ChangePassword", TestContext.Current.CancellationToken));

        // Act
        var page = await GetAsync(clerk, $"Admin/agreements/edit/{id}");
        using var content = new FormUrlEncodedContent([new("__RequestVerificationToken", token)]);
        using var billed = await clerk.PostAsync($"Admin/agreements/bill/{id}", content, TestContext.Current.CancellationToken);
        using var settings = await clerk.GetAsync($"Admin/Settings/{AgreementInvoicingConstants.SettingsGroupId}", TestContext.Current.CancellationToken);

        // What the clerk saves goes through; a collection mode or first day added to it changes nothing.
        var (action, fields) = TestForm.Read(page, "/agreements/edit/");
        await PostAsync(clerk, action, fields);

        foreach (var added in new KeyValuePair<string, string>[] { new("AgreementBilling.CollectionMode", nameof(AgreementCollectionMode.AutoPay)), new("AgreementBilling.BillFrom", "2020-01-01") })
        {
            (action, fields) = TestForm.Read(await GetAsync(clerk, $"Admin/agreements/edit/{id}"), "/agreements/edit/");
            await PostAsync(clerk, action, [.. fields, added]);
        }

        // Assert
        Assert.Contains("AgreementBilling_CollectionMode", page, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"AgreementBilling.CollectionMode\"", page, StringComparison.Ordinal);
        Assert.DoesNotContain("name=\"AgreementBilling.BillFrom\"", page, StringComparison.Ordinal);
        Assert.True((await ReadAsync(tenant, id)).TryGet<AgreementBillingTerms>(out var terms));
        Assert.Equal((AgreementCollectionMode.Manual, null), (terms.CollectionMode, terms.BillFrom));
        Assert.DoesNotContain("data-agreement-billing", page, StringComparison.Ordinal);
        Assert.Contains(billed.StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.Redirect, HttpStatusCode.NotFound });
        Assert.DoesNotContain("/agreements/edit/", billed.Headers.Location?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(HttpStatusCode.OK, settings.StatusCode);
        Assert.Contains("data-agreement-billing", await GetAsync(admin, $"Admin/agreements/edit/{id}"), StringComparison.Ordinal);
        Assert.Contains("DefaultCollectionMode", await GetAsync(admin, $"Admin/Settings/{AgreementInvoicingConstants.SettingsGroupId}"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnAgreementThatEndedDaysAgo_IsRenewedByTheHourlyTask_AndTheRenewalIsCharged()
    {
        // Arrange: billed and paid, then the site is down over its end.
        var tenant = await _host.CreateTenantAsync(_features);
        var accountId = await CreateAccountAsync(tenant);
        await KeepCardAsync(tenant, accountId);

        // The renewal is billed for the days of the month from today's, and the test provider picks what becomes of a charge
        // from its cents: a part of 300 is "processed" on the 28th of a month of 31 days, and never paid.
        var id = await CreateAgreementAsync(tenant, accountId, AgreementCollectionMode.AutoPay, AgreementStatus.Active, PriceThatProratesToWholeAmounts);
        await BillAsync(tenant, id);
        var end = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-3);
        await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.FindByIdAsync(id, TestContext.Current.CancellationToken);
            agreement.StartDate = end.AddDays(-40);
            agreement.EndDate = end;
            agreement.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = true, TermMonths = 12 };
            await manager.UpdateAsync(agreement, cancellationToken: TestContext.Current.CancellationToken);
        });

        // Act: a background task has a request too, of nobody, and the roles of the site are asked about them.
        await _host.InTenantAsync(tenant, async services =>
        {
            var accessor = services.GetRequiredService<IHttpContextAccessor>();
            var before = accessor.HttpContext;
            accessor.HttpContext = new DefaultHttpContext { RequestServices = services };

            try
            {
                await new AgreementsBackgroundTask().DoWorkAsync(services, TestContext.Current.CancellationToken);
            }
            finally
            {
                accessor.HttpContext = before;
            }
        });

        // Assert
        var ended = await ReadAsync(tenant, id);
        Assert.Equal(AgreementStatus.Renewed, ended.Status);
        await BillAsync(tenant, ended.RenewedById);
        await BillAsync(tenant, ended.RenewedById);
        var renewal = await ReadAsync(tenant, ended.RenewedById);
        Assert.Equal((AgreementStatus.Active, end.AddDays(1)), (renewal.Status, renewal.StartDate));
        var billed = (await FindAsync(tenant, renewal.ItemId)).Invoices.Select(invoice => invoice.InvoiceId).ToList();
        Assert.NotEmpty(billed);
        Assert.All((await ListInvoicesAsync(tenant)).Where(invoice => billed.Contains(invoice.ItemId)), invoice => Assert.Equal(InvoiceSettlement.Paid, invoice.Settlement));
    }

    [Fact]
    public async Task ACopy_IsntCollectedAutomatically_BecauseItsSourceIs()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(_features);
        var id = await CreateAgreementAsync(tenant, await CreateAccountAsync(tenant), AgreementCollectionMode.AutoPay);
        using var client = await _host.CreateAdminClientAsync(tenant);
        var token = OrchardTestHost.AntiforgeryToken(await GetAsync(client, $"Admin/agreements/edit/{id}"));

        // Act
        await PostAsync(client, $"Admin/agreements/clone/{id}", [new("__RequestVerificationToken", token)]);

        // Assert
        var copy = await _host.InTenantAsync(tenant, async services => (await services.GetRequiredService<IAgreementManager>().GetAllAsync(TestContext.Current.CancellationToken)).Single(agreement => agreement.ItemId != id));
        Assert.Equal(300m, Assert.Single(copy.Additions).UnitPrice);
        Assert.False(copy.TryGet<AgreementBillingTerms>(out _));
        Assert.True((await ReadAsync(tenant, id)).TryGet<AgreementBillingTerms>(out _));
    }

    [Fact]
    public async Task AVoidInvoice_IsShownOnTheCard_AndBilledAgainWhenAsked()
    {
        // Arrange
        var tenant = await _host.CreateTenantAsync(_features);
        var id = await CreateAgreementAsync(tenant, await CreateAccountAsync(tenant), AgreementCollectionMode.Manual, AgreementStatus.Active);
        await BillAsync(tenant, id);
        var invoice = Assert.Single(await ListInvoicesAsync(tenant));
        var voided = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IInvoiceCommandService>().VoidAsync(invoice.ItemId, "Wrong address", TestContext.Current.CancellationToken));
        Assert.True(voided.Succeeded, string.Join(" ", voided.Errors));
        await BillAsync(tenant, id);
        using var client = await _host.CreateAdminClientAsync(tenant);
        var page = await GetAsync(client, $"Admin/agreements/edit/{id}");
        var token = OrchardTestHost.AntiforgeryToken(page);
        await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.FindByIdAsync(id, TestContext.Current.CancellationToken);
            agreement.Put(new AgreementBillingTerms { CollectionMode = AgreementCollectionMode.AutoPay });
            await manager.UpdateAsync(agreement, cancellationToken: TestContext.Current.CancellationToken);
        });
        var automatic = await GetAsync(client, $"Admin/agreements/edit/{id}");

        // Act
        var before = await ListInvoicesAsync(tenant);
        await PostAsync(client, $"Admin/agreements/bill/{id}/again/{invoice.ItemId}", [new("__RequestVerificationToken", token)]);
        await PostAsync(client, $"Admin/agreements/bill/{id}/again/{invoice.ItemId}", [new("__RequestVerificationToken", token)]);

        // Assert
        Assert.Contains("data-agreement-void-invoice", page, StringComparison.Ordinal);
        Assert.DoesNotContain("as it comes to now, and charge it", page, StringComparison.Ordinal);
        Assert.Contains("as it comes to now, and charge it", automatic, StringComparison.Ordinal);
        Assert.Contains($"/agreements/bill/{id}/again/{invoice.ItemId}", page, StringComparison.OrdinalIgnoreCase);
        Assert.Single(before);
        Assert.Equal([InvoiceStatus.Open, InvoiceStatus.Void], (await ListInvoicesAsync(tenant)).Select(item => item.Status).Order());
        Assert.DoesNotContain("data-agreement-void-invoice", await GetAsync(client, $"Admin/agreements/edit/{id}"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnotherAccount_IsSaidOnTheCard_WithWhatTheOneBeforeOwes_AndTheEditorKeepsWhyAndFromWhen()
    {
        // Arrange: charged automatically, but the first account keeps no payment method.
        var tenant = await _host.CreateTenantAsync(_features);
        var (first, second) = (await CreateAccountAsync(tenant), await CreateAccountAsync(tenant));
        await KeepCardAsync(tenant, second);
        var id = await CreateAgreementAsync(tenant, first, AgreementCollectionMode.AutoPay, AgreementStatus.Active);
        await BillAsync(tenant, id);
        var invoice = Assert.Single(await ListInvoicesAsync(tenant));
        using var client = await _host.CreateAdminClientAsync(tenant);
        await _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.FindByIdAsync(id, TestContext.Current.CancellationToken);
            agreement.AccountId = second;
            await manager.UpdateAsync(agreement, cancellationToken: TestContext.Current.CancellationToken);
        });
        await BillAsync(tenant, id);
        await BillAsync(tenant, id);
        var changed = await ReadAsync(tenant, id);

        // Act: the page, then a save of it that says why and from when.
        var page = await GetAsync(client, $"Admin/agreements/edit/{id}");
        var (action, fields) = TestForm.Read(page, "/agreements/edit/");
        const string reason = "Agreement.Reason";
        const string date = "Agreement.EffectiveDate";
        Assert.Single(fields, field => field.Key == reason);
        Assert.Single(fields, field => field.Key == date);
        await PostAsync(client, action, [.. fields.Where(field => field.Key is not (reason or date)), new(reason, "Moved to the parent company"), new(date, changed.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))]);

        // Assert
        Assert.Contains("data-agreement-account-changed", page, StringComparison.Ordinal);
        Assert.Contains("data-agreement-other-account", page, StringComparison.Ordinal);
        Assert.Contains(invoice.Number, page, StringComparison.Ordinal);
        var still = Assert.Single(await ListInvoicesAsync(tenant));
        Assert.Equal((invoice.ItemId, InvoiceSettlement.Unpaid), (still.ItemId, still.Settlement));
        Assert.True(changed.TryGet<AgreementBillingTerms>(out var terms));
        Assert.Equal(AgreementCollectionMode.Manual, terms.CollectionMode);

        var amendments = await _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementAmendmentService>().ListAsync(id, TestContext.Current.CancellationToken));
        var amendment = amendments[0];
        Assert.Equal(("Moved to the parent company", changed.StartDate), (amendment.Reason, amendment.EffectiveDate));
    }

    [Fact]
    public async Task RecipesAndDeployment_CarryTheSettings_AndHowAnAgreementIsCollected()
    {
        // Arrange: a site set up from a recipe, and another to take it to.
        string[] features = [.. _features, "CrestApps.OrchardCore.Recipes", "OrchardCore.Deployment"];
        var tenant = await _host.CreateTenantAsync(features);
        var other = await _host.CreateTenantAsync(features);

        // Act
        await _host.Host.RunRecipeAsync(tenant.Name, new JsonObject
        {
            ["name"] = "AgreementBilling",
            ["steps"] = new JsonArray(
                new JsonObject
                {
                    ["name"] = "Settings",
                    [nameof(AgreementBillingSettings)] = new JsonObject { ["DefaultCollectionMode"] = "AutoPay", ["SendInvoices"] = true, ["CreditUnusedDays"] = false },
                },
                new JsonObject
                {
                    ["name"] = AgreementsConstants.RecipeStepName,
                    ["Agreements"] = new JsonArray(new JsonObject
                    {
                        ["Name"] = "Imported",
                        ["StartDate"] = "2026-01-01",
                        ["Currency"] = "USD",
                        ["Properties"] = new JsonObject { [nameof(AgreementBillingTerms)] = new JsonObject { ["CollectionMode"] = "Manual", ["BillFrom"] = "2027-01-01" } },
                    }),
                }),
        });

        var exported = await _host.InTenantAsync(tenant, async services =>
        {
            var plan = new DeploymentPlan
            {
                Name = "Agreement billing",
                DeploymentSteps = [new SiteSettingsPropertyDeploymentStep<AgreementBillingSettings>(), new AgreementsDeploymentStep()],
            };
            var result = new DeploymentPlanResult(new NoFiles(), new RecipeDescriptor { Name = "AgreementBilling" });

            await services.GetRequiredService<IDeploymentManager>().ExecuteDeploymentPlanAsync(plan, result);
            await result.FinalizeAsync();

            return result.Recipe;
        });
        await _host.Host.RunRecipeAsync(other.Name, exported);

        // Assert
        foreach (var site in new[] { tenant, other })
        {
            var (settings, agreement) = await _host.InTenantAsync(site, async services => (
                await services.GetRequiredService<ISiteService>().GetSettingsAsync<AgreementBillingSettings>(),
                (await services.GetRequiredService<IAgreementManager>().GetAllAsync(TestContext.Current.CancellationToken)).Single()));

            Assert.Equal((AgreementCollectionMode.AutoPay, true, false), (settings.DefaultCollectionMode, settings.SendInvoices, settings.CreditUnusedDays));
            Assert.True(agreement.TryGet<AgreementBillingTerms>(out var terms));
            Assert.Equal((AgreementCollectionMode.Manual, new DateOnly(2027, 1, 1)), (terms.CollectionMode, terms.BillFrom));
        }
    }

    [Fact]
    public async Task AChargeTickedOnTheRevisionOfAReturnedInvoice_IsRefusedOnItsPage_WhichKeepsTheRest()
    {
        // Arrange: paid with the card and returned by the bank; then revised.
        var tenant = await _host.CreateTenantAsync(_features);
        var accountId = await CreateAccountAsync(tenant);
        await KeepCardAsync(tenant, accountId);
        var id = await CreateAgreementAsync(tenant, accountId, AgreementCollectionMode.AutoPay, AgreementStatus.Active);
        await BillAsync(tenant, id);
        var invoice = Assert.Single(await ListInvoicesAsync(tenant));
        Assert.Equal(InvoiceSettlement.Paid, invoice.Settlement);
        await _host.InTenantAsync(tenant, async services =>
        {
            var transaction = await services.GetRequiredService<ITransactionManager>().FindByIdAsync(invoice.TransactionId, TestContext.Current.CancellationToken);
            var payment = transaction.Events.Last(entry => entry.Type == TransactionEventType.PaymentRecorded);
            var returned = await services.GetRequiredService<ITransactionCommandService>().RecordPaymentReturnAsync(transaction.ItemId, payment.PaymentAttemptId, "R10", "Not authorized", TestContext.Current.CancellationToken);
            Assert.True(returned.Succeeded, string.Join(" ", returned.Errors));
        });
        await _host.InTenantAsync(tenant, async services =>
        {
            var revised = await services.GetRequiredService<IInvoiceCommandService>().ReviseAsync(invoice.ItemId, TestContext.Current.CancellationToken);
            Assert.True(revised.Succeeded, string.Join(" ", revised.Errors));
        });
        var revision = (await ListInvoicesAsync(tenant)).Single(item => item.RevisionOfId == invoice.ItemId);
        using var client = await _host.CreateAdminClientAsync(tenant);

        // Act
        var path = $"Admin/invoices/Edit/{revision.ItemId}";

        // The form has no action: it posts to the page itself.
        var page = (await GetAsync(client, path)).Replace("<form method=\"post\" class=\"no-multisubmit\">", "<form action=\"draft-form\" method=\"post\">", StringComparison.Ordinal);
        var fields = TestForm.Read(page, "draft-form").Fields;
        using var content = new FormUrlEncodedContent([.. fields.Where(field => field.Key is not ("AutoCharge" or "Reference")), new("AutoCharge", "true"), new("Reference", "Project Contoso"), new("submit", "update")]);
        using var response = await client.PostAsync(path, content, TestContext.Current.CancellationToken);
        var refused = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var saved = (await ListInvoicesAsync(tenant)).Single(item => item.ItemId == revision.ItemId);

        // Assert
        Assert.DoesNotContain(fields, field => field.Key == "AutoCharge" && field.Value == "true");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("can&#x27;t be charged automatically either", refused, StringComparison.Ordinal);
        Assert.Contains("Project Contoso", refused, StringComparison.Ordinal);
        Assert.Equal((false, revision.Reference), (saved.AutoCharge, saved.Reference));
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

    private Task<CustomerPaymentMethod> KeepCardAsync(TestTenant tenant, string accountId)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<ISavedPaymentMethodStore>().SaveAsync(
            new PartyRef(PartyKinds.Account, accountId),
            new SavedPaymentMethod { ProviderKey = "test", CustomerReference = "test_cus_1", PaymentMethodReference = "test_pm_1", Brand = "visa", Last4 = "4242", ExpirationMonth = 12, ExpirationYear = 2040 },
            cancellationToken: TestContext.Current.CancellationToken));

    // An agreement in force since the first of this month, billed monthly in advance.
    private Task<string> CreateAgreementAsync(TestTenant tenant, string accountId, AgreementCollectionMode? mode, AgreementStatus status = AgreementStatus.Draft, decimal monthlyPrice = 300m)
        => _host.InTenantAsync(tenant, async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.NewAsync(cancellationToken: TestContext.Current.CancellationToken);
            var today = DateTime.UtcNow;

            agreement.Name = "Managed services";
            agreement.AccountId = accountId;
            agreement.Currency = "USD";
            agreement.TimeZoneId = "UTC";
            agreement.Status = status;
            agreement.StartDate = new DateOnly(today.Year, today.Month, 1);
            agreement.Additions = [new AgreementAddition { Id = "support", Description = "Support", Quantity = 1, UnitPrice = monthlyPrice, ProRata = AdditionProRata.Daily }];

            if (mode is { } value)
            {
                agreement.Put(new AgreementBillingTerms { CollectionMode = value });
            }

            SignIn(services);

            var validation = await manager.ValidateAsync(agreement, TestContext.Current.CancellationToken);
            Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
            await manager.CreateAsync(agreement, TestContext.Current.CancellationToken);

            return agreement.ItemId;
        });

    // An agreement that is charged for the days of the month that are over is put in force by someone who may.
    private static void SignIn(IServiceProvider services)
        => services.GetRequiredService<IHttpContextAccessor>().HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "admin"), new Claim(ClaimTypes.Name, "admin"), new Claim(ClaimTypes.Role, "Administrator")], "Test"));

    // As the hourly task does it. What a payment settles is written once the scope ends, so a second call sees it.
    private Task<AgreementBillingResult> BillAsync(TestTenant tenant, string id)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementBillingService>().StartAsync(id, cancellationToken: TestContext.Current.CancellationToken));

    private Task<AgreementBillingRecord> FindAsync(TestTenant tenant, string id)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementBillingService>().FindAsync(id, TestContext.Current.CancellationToken));

    private Task<Agreement> ReadAsync(TestTenant tenant, string id)
        => _host.InTenantAsync(tenant, services => services.GetRequiredService<IAgreementManager>().FindByIdAsync(id, TestContext.Current.CancellationToken).AsTask());

    private Task<Invoice[]> ListInvoicesAsync(TestTenant tenant)
        => _host.InTenantAsync(tenant, async services =>
            (await services.GetRequiredService<IInvoiceManager>().PageAsync(1, 50, new InvoiceQuery(), TestContext.Current.CancellationToken)).Entries.ToArray());

    private static async Task<string> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path} answered {response.StatusCode}.");

        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    // Posts a form that is expected to be accepted, which answers with a redirect.
    private static async Task PostAsync(HttpClient client, string path, IEnumerable<KeyValuePair<string, string>> fields)
    {
        using var content = new FormUrlEncodedContent(fields);
        using var response = await client.PostAsync(path, content, TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == HttpStatusCode.Redirect, $"{path} answered {response.StatusCode}.");
    }

    private sealed class NoFiles : IFileBuilder
    {
        public Task SetFileAsync(string subpath, Stream stream)
            => Task.CompletedTask;
    }
}
