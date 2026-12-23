using System.Net;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.BusinessDocuments.Models;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// An account's admin keeps cards for the account, through Stripe's own page, and invoices billed to the account are charged
/// to them; nobody else reaches them, whatever ids they send.
/// </summary>
public sealed class AccountPaymentMethodsTests : IClassFixture<AccountPaymentMethodsFixture>
{
    private const string ManagePermission = "ManageOwnPaymentMethods";

    private readonly AccountPaymentMethodsFixture _site;

    public AccountPaymentMethodsTests(AccountPaymentMethodsFixture site)
    {
        _site = site;
    }

    [Fact]
    public async Task AnAccountsAdmin_AddsACardAtStripe_AndTheAccountsInvoiceIsChargedToIt()
    {
        // Arrange
        var account = await _site.CreateAccountAsync();
        using var admin = await _site.SignInAsync(account.Admin);

        // Act 1: the admin asks to add a card and is sent to Stripe's page.
        var (setupId, returnUrl) = await BeginAtStripeAsync(admin, account);

        // Assert 1: Stripe was asked for a card only, for the account's customer, and told whose setup it is.
        var setup = _site.Stripe.Setups[setupId];
        Assert.Equal("setup", setup["mode"]);
        Assert.Equal("card", setup["allowed_payment_method_types[0]"]);
        Assert.Equal((PartyKinds.Account, account.Id), (setup["metadata[owner_kind]"], setup["metadata[owner_id]"]));
        Assert.Equal(account.Name, _site.Stripe.Customers[setup["customer"]]["name"]);
        Assert.Contains("session_id={CHECKOUT_SESSION_ID}", setup["success_url"], StringComparison.Ordinal);
        Assert.Empty(await ListAsync(account));

        // Act 2: the card is typed at Stripe, which sends the admin back.
        _site.Stripe.FinishedSetups[setupId] = "pm_account";
        await ReturnAsync(admin, returnUrl);

        // Assert 2: the account keeps it, as its default.
        var kept = Assert.Single(await ListAsync(account));
        Assert.True(kept.IsDefault);
        Assert.Equal(("Stripe", setup["customer"], "pm_account", "1881"), (kept.PaymentMethod.ProviderKey, kept.PaymentMethod.CustomerReference, kept.PaymentMethod.PaymentMethodReference, kept.PaymentMethod.Last4));
        Assert.Contains("1881", await GetPageAsync(admin, account), StringComparison.Ordinal);

        // Act 3: an invoice billed to the account and charged automatically is issued.
        var transactionId = await IssueInvoiceAsync(account);

        // Assert 3: Stripe took it from that card with nobody present, and the invoice is paid.
        var charge = Assert.Single(_site.Stripe.Charges.Values, form => form["customer"] == setup["customer"]);
        Assert.Equal(("pm_account", "10000", "true", "true"), (charge["payment_method"], charge["amount"], charge["off_session"], charge["confirm"]));

        var transaction = await _site.InTenantAsync(services => services.GetRequiredService<ITransactionManager>().FindByIdAsync(transactionId, TestContext.Current.CancellationToken).AsTask());
        Assert.Equal((TransactionStatus.Paid, 0m), (transaction.Status, transaction.OutstandingAmount));

        // Act 4: a second card goes on the same Stripe customer.
        var (secondSetupId, _) = await BeginAtStripeAsync(admin, account);

        Assert.Equal(setup["customer"], _site.Stripe.Setups[secondSetupId]["customer"]);
    }

    [Fact]
    public async Task AnAccountsScheduledInvoice_IsChargedPaymentByPayment_ToTheAccountsCard()
    {
        // Arrange: the account keeps a card, and an invoice of 100 USD is due in two payments, charged automatically.
        var account = await _site.CreateAccountAsync();
        var kept = await KeepAsync(account, "pm_schedule");
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        // Act
        await IssueInvoiceAsync(account, configure: invoice => invoice.Schedule =
        [
            new() { DueDate = today.AddDays(10), Amount = 60m },
            new() { DueDate = today.AddDays(40), Amount = 40m },
        ]);

        // Assert 1: an installment plan splits it, and nothing is charged before its date.
        Transaction[] payments = [.. (await ListTransactionsAsync(account)).Where(transaction => transaction.AutoCharge is not null).OrderBy(transaction => transaction.DueUtc)];

        Assert.Equal([60m, 40m], payments.Select(payment => payment.TotalAmount));
        Assert.DoesNotContain(_site.Stripe.Charges.Values, form => form["payment_method"] == "pm_schedule");

        // Act: the first payment's day comes.
        var charged = await _site.InTenantAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>()
            .ChargeAsync(payments[0].ItemId, TestContext.Current.CancellationToken));

        // Assert 2: Stripe took the first payment only, from the account's card.
        Assert.True(charged.Succeeded, string.Join(" ", charged.Errors));
        Assert.Equal(SavedPaymentMethodChargeStatus.Succeeded, charged.ChargeStatus);

        var charge = Assert.Single(_site.Stripe.Charges.Values, form => form["payment_method"] == "pm_schedule");
        Assert.Equal((kept.PaymentMethod.CustomerReference, "6000"), (charge["customer"], charge["amount"]));

        var after = await ListTransactionsAsync(account);
        Assert.Equal(TransactionStatus.Paid, after.Single(transaction => transaction.ItemId == payments[0].ItemId).Status);
        Assert.Equal(TransactionStatus.Pending, after.Single(transaction => transaction.ItemId == payments[1].ItemId).Status);
    }

    [Fact]
    public async Task ACardChargeWhoseAnswerWasLost_IsAskedForAgain_NotTakenTwice_WhateverTheDefaultIsNow()
    {
        // Arrange: Stripe takes the money, the answer is lost, and its search doesn't find the charge.
        var account = await _site.CreateAccountAsync();
        await KeepAsync(account, "pm_lost");
        _site.Stripe.LostAnswers["pm_lost"] = true;

        // Act 1: the invoice is charged when it is issued.
        var transactionId = await IssueInvoiceAsync(account);

        // Assert 1: nobody says it was declined, and the charge waits for its outcome.
        var transaction = Assert.Single(await ListTransactionsAsync(account));
        Assert.Equal((TransactionStatus.Outstanding, 0m), (transaction.Status, transaction.AmountPaid));
        Assert.NotNull(transaction.AutoCharge?.ProcessingAttemptId);
        Assert.Equal(0, transaction.AutoCharge.Attempts);

        // Act 2: the account picks another card as its default, and Stripe can be reached again when the hourly task retries.
        var other = await KeepAsync(account, "pm_after_lost");
        Assert.True(await _site.InTenantAsync(services => services.GetRequiredService<ISavedPaymentMethodStore>().SetDefaultAsync(new PartyRef(PartyKinds.Account, account.Id), other.ItemId, TestContext.Current.CancellationToken)));
        _site.Stripe.LostAnswers.TryRemove("pm_lost", out _);
        var retried = await _site.InTenantAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().ChargeAsync(transactionId, TestContext.Current.CancellationToken));

        // Assert 2: Stripe took it once, from the card it was first asked for, and the invoice is paid.
        Assert.Equal(SavedPaymentMethodChargeStatus.Succeeded, retried.ChargeStatus);
        Assert.Single(_site.Stripe.Charges.Values, form => form["payment_method"] == "pm_lost");
        Assert.DoesNotContain(_site.Stripe.Charges.Values, form => form["payment_method"] == "pm_after_lost");

        transaction = Assert.Single(await ListTransactionsAsync(account));
        Assert.Equal((TransactionStatus.Paid, 100m), (transaction.Status, transaction.AmountPaid));
    }

    [Fact]
    public async Task AnAccountThatRemovedEveryCard_KeepsItsStripeCustomer()
    {
        // Arrange: the account's only card is removed.
        var account = await _site.CreateAccountAsync();
        using var admin = await _site.SignInAsync(account.Admin);
        var (setupId, returnUrl) = await BeginAtStripeAsync(admin, account);
        _site.Stripe.FinishedSetups[setupId] = "pm_removed";
        await ReturnAsync(admin, returnUrl);
        var kept = Assert.Single(await ListAsync(account));
        Assert.Equal(HttpStatusCode.Redirect, await PostAsync(admin, $"{Path(account)}/{kept.ItemId}/remove"));
        Assert.Empty(await ListAsync(account));

        // Act
        var (againId, _) = await BeginAtStripeAsync(admin, account);

        // Assert
        Assert.Equal(_site.Stripe.Setups[setupId]["customer"], _site.Stripe.Setups[againId]["customer"]);
    }

    [Fact]
    public async Task AReturnOpenedAgain_NeverBringsBackARemovedCard()
    {
        // Arrange: a card added at Stripe and removed since.
        var account = await _site.CreateAccountAsync();
        using var admin = await _site.SignInAsync(account.Admin);
        var (setupId, returnUrl) = await BeginAtStripeAsync(admin, account);
        _site.Stripe.FinishedSetups[setupId] = "pm_once";
        await ReturnAsync(admin, returnUrl);
        var kept = Assert.Single(await ListAsync(account));
        Assert.Equal(HttpStatusCode.Redirect, await PostAsync(admin, $"{Path(account)}/{kept.ItemId}/remove"));

        // Act: the return address is opened again, for example from the browser's history.
        await ReturnAsync(admin, returnUrl);

        // Assert
        Assert.Empty(await ListAsync(account));
    }

    [Fact]
    public async Task ThePage_SaysWhoAddedEachCard()
    {
        // Arrange: the admin adds a card, and another is kept by nobody signed in.
        var account = await _site.CreateAccountAsync();
        using var admin = await _site.SignInAsync(account.Admin);
        await PostAsync(admin, Path(account) + "/add", ("providerKey", "test"));
        await KeepAsync(account, "pm_2");

        // Act
        var html = await GetPageAsync(admin, account);

        // Assert
        Assert.Equal(1, html.Split("by " + account.Admin).Length - 1);
    }

    [Fact]
    public async Task ASetupLeftUnfinishedAtStripe_KeepsNothing()
    {
        // Arrange
        var account = await _site.CreateAccountAsync();
        using var admin = await _site.SignInAsync(account.Admin);
        var (_, returnUrl) = await BeginAtStripeAsync(admin, account);

        // Act: the admin opens the return address without finishing.
        await ReturnAsync(admin, returnUrl);

        // Assert
        Assert.Empty(await ListAsync(account));
    }

    [Fact]
    public async Task AReturnThatNamesAnotherAccountsSetup_KeepsNothing()
    {
        // Arrange: Fabrikam's admin finished a setup; the other account's admin began one of their own.
        var fabrikam = await _site.CreateAccountAsync();
        var other = await _site.CreateAccountAsync();
        using var fabrikamAdmin = await _site.SignInAsync(fabrikam.Admin);
        using var otherAdmin = await _site.SignInAsync(other.Admin);

        var (fabrikamSetupId, fabrikamReturnUrl) = await BeginAtStripeAsync(fabrikamAdmin, fabrikam);
        var (otherSetupId, otherReturnUrl) = await BeginAtStripeAsync(otherAdmin, other);
        _site.Stripe.FinishedSetups[fabrikamSetupId] = "pm_fabrikam";

        // Act: the other admin comes back with Fabrikam's setup, then with Fabrikam's whole return query.
        await ReturnAsync(otherAdmin, otherReturnUrl.Replace(otherSetupId, fabrikamSetupId, StringComparison.Ordinal));
        await ReturnAsync(otherAdmin, Path(other) + "/added" + fabrikamReturnUrl[fabrikamReturnUrl.IndexOf('?', StringComparison.Ordinal)..]);

        using var refused = await otherAdmin.GetAsync(fabrikamReturnUrl, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        Assert.Empty(await ListAsync(other));
        Assert.Empty(await ListAsync(fabrikam));
    }

    [Fact]
    public async Task AnotherAccountsAdmin_AndThisAccountsPlainMember_ReachNoneOfItsPaymentMethods()
    {
        // Arrange: Fabrikam keeps two payment methods, and the other account one.
        var fabrikam = await _site.CreateAccountAsync();
        var other = await _site.CreateAccountAsync();
        var first = await KeepAsync(fabrikam, "pm_1");
        var second = await KeepAsync(fabrikam, "pm_2");
        var otherOwn = await KeepAsync(other, "pm_other");

        foreach (var userName in new[] { other.Admin, fabrikam.Buyer })
        {
            using var intruder = await _site.SignInAsync(userName);

            // Act and assert: every address of Fabrikam's page is "not found" to them, whatever the case of the kind.
            foreach (var path in new[] { Path(fabrikam), Path(fabrikam, "account") })
            {
                using var page = await intruder.GetAsync(path, TestContext.Current.CancellationToken);

                Assert.Equal(HttpStatusCode.NotFound, page.StatusCode);
                Assert.Equal(HttpStatusCode.NotFound, await PostAsync(intruder, path + "/add", ("providerKey", "test")));
                Assert.Equal(HttpStatusCode.NotFound, await PostAsync(intruder, $"{path}/{second.ItemId}/default"));
                Assert.Equal(HttpStatusCode.NotFound, await PostAsync(intruder, $"{path}/{first.ItemId}/remove"));
            }
        }

        // Act: the other admin names Fabrikam's payment methods on their own account's page.
        using var otherAdmin = await _site.SignInAsync(other.Admin);
        Assert.Equal(HttpStatusCode.Redirect, await PostAsync(otherAdmin, $"{Path(other)}/{second.ItemId}/default"));
        Assert.Equal(HttpStatusCode.Redirect, await PostAsync(otherAdmin, $"{Path(other)}/{first.ItemId}/remove"));

        // Assert: both accounts keep what they had, with the defaults they had, and the other's page shows only its own.
        var kept = await ListAsync(fabrikam);
        Assert.Equal([(first.ItemId, true), (second.ItemId, false)], kept.Select(method => (method.ItemId, method.IsDefault)));
        Assert.Equal(otherOwn.ItemId, Assert.Single(await ListAsync(other)).ItemId);

        var html = await GetPageAsync(otherAdmin, other);
        Assert.Contains(otherOwn.ItemId, html, StringComparison.Ordinal);
        Assert.DoesNotContain(first.ItemId, html, StringComparison.Ordinal);
        Assert.DoesNotContain(second.ItemId, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATransactionOfAnotherAccount_IsNeverChargedToAnAccountsPaymentMethod_NamedById()
    {
        // Arrange: the other account owes an invoice; Fabrikam keeps a payment method.
        var fabrikam = await _site.CreateAccountAsync();
        var other = await _site.CreateAccountAsync();
        var fabrikams = await KeepAsync(fabrikam, "pm_fabrikam");
        var transactionId = await IssueInvoiceAsync(other, autoCharge: false);

        // Act
        var (charged, scheduled) = await _site.InTenantAsync(async services => (
            await services.GetRequiredService<ITransactionCommandService>().ChargeSavedPaymentMethodAsync(transactionId, fabrikams.ItemId, TestContext.Current.CancellationToken),
            await services.GetRequiredService<ISavedPaymentMethodChargeService>().ScheduleAsync(transactionId, fabrikams.ItemId, DateTime.UtcNow, TestContext.Current.CancellationToken)));

        // Assert
        Assert.False(charged.Succeeded);
        Assert.False(scheduled.Succeeded);
        Assert.DoesNotContain(_site.Stripe.Charges.Values, form => form["payment_method"] == "pm_fabrikam");
    }

    [Fact]
    public async Task AnAccountsAdminWithoutThePermission_ManagesNothing()
    {
        // Arrange: a site updated from before the permission existed, where no role has it yet.
        var account = await _site.CreateAccountAsync();
        var method = await KeepAsync(account, "pm_1");
        using var admin = await _site.SignInAsync(account.Admin);

        await _site.SetAuthenticatedPermissionAsync(ManagePermission, granted: false);

        try
        {
            // Act and assert
            using var page = await admin.GetAsync(Path(account), TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.NotFound, page.StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, await PostAsync(admin, Path(account) + "/add", ("providerKey", "test")));
            Assert.Equal(HttpStatusCode.NotFound, await PostAsync(admin, $"{Path(account)}/{method.ItemId}/default"));
            Assert.Equal(HttpStatusCode.NotFound, await PostAsync(admin, $"{Path(account)}/{method.ItemId}/remove"));
            Assert.Single(await ListAsync(account));
        }
        finally
        {
            await _site.SetAuthenticatedPermissionAsync(ManagePermission, granted: true);
        }
    }

    [Fact]
    public async Task AnAccountsAdmin_ManagesItsPaymentMethods_WhateverTheCaseOfTheKindInTheAddress()
    {
        // Arrange
        var account = await _site.CreateAccountAsync();
        using var admin = await _site.SignInAsync(account.Admin);

        // Act: party kinds compare without case, so this address is the account's too.
        Assert.Equal(HttpStatusCode.Redirect, await PostAsync(admin, Path(account, "account") + "/add", ("providerKey", "test")));

        // Assert: the payment method is kept under the account's own reference. Some databases find a kind written in another
        // case, but a charge compares the owner exactly and would refuse it.
        var kept = Assert.Single(await ListAsync(account));
        Assert.Equal(new PartyRef(PartyKinds.Account, account.Id), kept.Owner);

        // Act and assert: its admin makes another one the default, and removes the first.
        var second = await KeepAsync(account, "pm_2");
        Assert.Equal(HttpStatusCode.Redirect, await PostAsync(admin, $"{Path(account)}/{second.ItemId}/default"));
        Assert.Equal(second.ItemId, Assert.Single(await ListAsync(account), method => method.IsDefault).ItemId);

        Assert.Equal(HttpStatusCode.Redirect, await PostAsync(admin, $"{Path(account)}/{kept.ItemId}/remove"));
        Assert.Equal(second.ItemId, Assert.Single(await ListAsync(account)).ItemId);
    }

    private static string Path(TestAccount account, string kind = PartyKinds.Account)
        => $"/account/billing/{kind}/{account.Id}/payment-methods";

    private static async Task<string> GetPageAsync(HttpClient http, TestAccount account)
    {
        using var response = await http.GetAsync(Path(account), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        return await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
    }

    // Posts with a valid antiforgery token, so what refuses the post is the access check.
    private static async Task<HttpResponseMessage> SendFormAsync(HttpClient http, string path, params (string Name, string Value)[] fields)
    {
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = OrchardTestHost.AntiforgeryToken(await http.GetStringAsync("ChangePassword", TestContext.Current.CancellationToken)),
        };

        foreach (var (name, value) in fields)
        {
            form[name] = value;
        }

        return await http.PostAsync(path, new FormUrlEncodedContent(form), TestContext.Current.CancellationToken);
    }

    private static async Task<HttpStatusCode> PostAsync(HttpClient http, string path, params (string Name, string Value)[] fields)
    {
        using var response = await SendFormAsync(http, path, fields);

        return response.StatusCode;
    }

    // Starts adding a card through Stripe; returns the setup and the address Stripe sends the person back to.
    private async Task<(string SetupId, string ReturnUrl)> BeginAtStripeAsync(HttpClient http, TestAccount account)
    {
        using var response = await SendFormAsync(http, Path(account) + "/add", ("providerKey", "Stripe"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("https://checkout.stripe.com/", response.Headers.Location?.ToString(), StringComparison.Ordinal);

        var setupId = response.Headers.Location.Segments[^1];

        return (setupId, _site.Stripe.Setups[setupId]["success_url"].Replace("{CHECKOUT_SESSION_ID}", setupId, StringComparison.Ordinal));
    }

    private static async Task ReturnAsync(HttpClient http, string returnUrl)
    {
        using var response = await http.GetAsync(returnUrl, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private Task<IReadOnlyList<CustomerPaymentMethod>> ListAsync(TestAccount account)
        => _site.InTenantAsync(services => services.GetRequiredService<ISavedPaymentMethodStore>()
            .ListAsync(new PartyRef(PartyKinds.Account, account.Id), TestContext.Current.CancellationToken));

    private Task<CustomerPaymentMethod> KeepAsync(TestAccount account, string reference)
        => _site.InTenantAsync(services => services.GetRequiredService<ISavedPaymentMethodStore>().SaveAsync(
            new PartyRef(PartyKinds.Account, account.Id),
            new SavedPaymentMethod { ProviderKey = "Stripe", CustomerReference = "cus_" + account.Id, PaymentMethodReference = reference, Brand = "visa", Last4 = "4242", ExpirationMonth = 12, ExpirationYear = 2040 },
            cancellationToken: TestContext.Current.CancellationToken));

    // The transactions the account owes.
    private Task<Transaction[]> ListTransactionsAsync(TestAccount account)
        => _site.InTenantAsync(async services =>
        {
            var transactions = await services.GetRequiredService<ITransactionManager>().PageAsync(1, 50, new TransactionQuery { Payers = [new PartyRef(PartyKinds.Account, account.Id)] }, TestContext.Current.CancellationToken);

            return transactions.Entries.ToArray();
        });

    // Issues an invoice of 100 USD billed to the account; returns its transaction.
    private async Task<string> IssueInvoiceAsync(TestAccount account, bool autoCharge = true, Action<Invoice> configure = null)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var draftId = await _site.InTenantAsync(async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();
            var invoice = await manager.NewAsync(cancellationToken: cancellationToken);

            invoice.Currency = "USD";
            invoice.AutoCharge = autoCharge;
            invoice.BillTo = new DocumentParty
            {
                Party = new PartyRef(PartyKinds.Account, account.Id),
                Contact = new ContactInfo { Name = account.Name, Email = "ap@example.com" },
            };
            invoice.Lines.Add(new DocumentLine { Id = "line-1", Name = "Consulting", Quantity = 2m, UnitPrice = 50m });

            configure?.Invoke(invoice);

            await manager.CreateAsync(invoice, cancellationToken);

            return invoice.ItemId;
        });

        return await _site.InTenantAsync(async services =>
        {
            var issued = await services.GetRequiredService<IInvoiceCommandService>().IssueAsync(draftId, cancellationToken);
            Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

            return issued.Invoice.TransactionId;
        });
    }
}
