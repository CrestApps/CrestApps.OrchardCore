using System.Text;
using System.Text.Json.Nodes;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.AchOrigination.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Core.Services;
using CrestApps.OrchardCore.Banking.BankDebits.Models;
using CrestApps.OrchardCore.Banking.BankDebits.Services;
using CrestApps.OrchardCore.Banking.Disbursements;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Checkout.BankDebits;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PlaywrightTests.Infrastructure;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Testing.Playwright;
using CrestApps.OrchardCore.Tests.AchOrigination;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using OrchardCore.BackgroundTasks;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.PlaywrightTests.Checkout;

/// <summary>
/// A customer adds a bank account, verifies it with two small deposits, allows payments from it and pays an invoice; the
/// store makes the bank file and sends it, the payment clears, and then the bank returns it. At desktop and phone width.
/// </summary>
public sealed class BankDebitsJourneyTests
{
    private const string StorefrontTheme = "CrestApps.OrchardCore.StorefrontTheme";
    private const string OriginatorName = "Contoso bank debits";
    private const string SmallOriginatorName = "Contoso small debits";
    private const string SignerName = "Pat Payer";

    private static readonly string[] _features =
    [
        UsersConstants.Feature.Account,
        AccountsConstants.MembersFeature,
        InvoicingConstants.Features.Area,
        CheckoutBankDebitsConstants.Features.Area,
        StorefrontTheme,
    ];

    // The close button of a notification, and the status filters of admin lists, whose select Orchard Core's
    // bootstrap-select replaces with a button that shows no focus.
    private static readonly string[] _upstreamFindings =
    [
        "target-size: button.btn-close",
        "focus-visible: button \"All statuses\"",
        "focus-visible: button \"All kinds\"",
    ];

    private static readonly SemaphoreSlim _setUp = new(1, 1);
    private static bool _isSetUp;

    private readonly SiteFixture _site;

    public BankDebitsJourneyTests(SiteFixture site)
    {
        _site = site;
    }

    public static TheoryData<string> Viewports => [.. Viewport.All.Select(viewport => viewport.Name)];

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task ACustomerPaysFromABankAccount_ItClears_AndTheBankReturnsIt(string viewportName)
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its account in the hosted site.");
        }

        var viewport = Viewport.Named(viewportName);

        await using var customer = await _site.OpenAsync(viewport, signedIn: false);
        await SetUpAsync();

        var (account, accountName, customerName) = await CreateAccountAsync();
        var invoice = await IssueInvoiceAsync(account, accountName);
        var number = Random.Shared.NextInt64(1_000_000_000, 9_999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var accounts = $"account/billing/{account.Kind}/{account.Id}/bank-accounts";
        var item = customer.Page.Locator("[data-bank-account]");

        await customer.SignInAsync(customerName, TestSiteLogin.Password);

        // Act and assert 1: the account is added. A mistyped number says so next to the field, and only the last digits are
        // ever shown.
        await OpenAsync(customer, accounts);
        await CheckAsync(customer, "bank-debits-accounts-empty");
        await OpenAsync(customer, accounts + "/add");
        await CheckAsync(customer, "bank-debits-account-add");
        await FillAccountAsync(customer, number, number[..^1] + (number[^1] == '9' ? '8' : '9'));
        await LeaveAsync(customer, () => SubmitAsync(customer, "[data-bank-account-add]"));
        await Expect(customer.Page.Locator(".invalid-feedback:visible")).Not.ToHaveCountAsync(0);
        Assert.DoesNotContain(number, await customer.Page.ContentAsync(), StringComparison.Ordinal);
        await CheckAsync(customer, "bank-debits-account-add-invalid");
        await FillAccountAsync(customer, number, number);
        await LeaveAsync(customer, () => SubmitAsync(customer, "[data-bank-account-add]"));
        await Expect(item).ToHaveAttributeAsync("data-bank-account-status", nameof(BankAccountStatus.VerificationSent));
        Assert.DoesNotContain(number, await customer.Page.ContentAsync(), StringComparison.Ordinal);
        await CheckAsync(customer, "bank-debits-account-being-verified");

        // Act and assert 2: the deposits are sent. A wrong try is refused, the right amounts verify the account.
        var bankAccountId = await item.GetAttributeAsync("data-bank-account");
        var (first, second) = await SendDepositsAsync(bankAccountId);

        await OpenAsync(customer, accounts);
        await CheckAsync(customer, "bank-debits-account-confirm");
        await ConfirmAsync(customer, first == 99 ? 98 : 99, first == 99 ? 98 : 99);
        await Expect(item).ToHaveAttributeAsync("data-bank-account-status", nameof(BankAccountStatus.VerificationSent));
        await Expect(item).ToContainTextAsync("2 tries left");
        await ConfirmAsync(customer, first, second);
        await Expect(item).ToHaveAttributeAsync("data-bank-account-status", nameof(BankAccountStatus.Verified));
        await CheckAsync(customer, "bank-debits-account-verified");

        // Act and assert 3: nothing is allowed until the authorization is signed.
        await Expect(item).ToContainTextAsync("No payment is allowed from this account yet.");
        await LeaveAsync(customer, () => customer.Page.GetByRole(AriaRole.Link, new() { Name = "Allow payments" }).ClickAsync());
        await customer.Page.Locator("#MaxAmount").FillAsync("500");
        await customer.Page.Locator("#holder-business").CheckAsync();
        // The site only knows a login name, which is not a name to sign with.
        await Expect(customer.Page.Locator("#SignerName")).ToHaveValueAsync(string.Empty);
        await customer.Page.Locator("#SignerName").FillAsync(SignerName);
        await CheckAsync(customer, "bank-debits-authorize");
        await SubmitAsync(customer, "[data-bank-account-authorize]");
        await customer.Page.Locator("[data-signature-form]").WaitForAsync();

        // Who leaves the signing page gets back to it from the account, by its link and by allowing the same payments again.
        await OpenAsync(customer, accounts);
        await Expect(customer.Page.Locator("[data-bank-account-authorization='Pending']")).ToHaveCountAsync(1);
        await CheckAsync(customer, "bank-debits-account-waits-for-signature");
        await LeaveAsync(customer, () => customer.Page.GetByRole(AriaRole.Link, new() { Name = "Read and sign" }).ClickAsync());
        await CheckAsync(customer, "bank-debits-authorization-waits");
        await LeaveAsync(customer, () => customer.Page.GetByRole(AriaRole.Button, new() { Name = "Review and sign" }).ClickAsync());
        await customer.Page.Locator("[data-signature-form]").WaitForAsync();
        await OpenAsync(customer, accounts);
        await LeaveAsync(customer, () => customer.Page.GetByRole(AriaRole.Link, new() { Name = "Allow payments" }).ClickAsync());
        await customer.Page.Locator("#MaxAmount").FillAsync("500");
        await customer.Page.Locator("#holder-business").CheckAsync();
        await customer.Page.Locator("#SignerName").FillAsync(SignerName);
        await LeaveAsync(customer, () => SubmitAsync(customer, "[data-bank-account-authorize]"));
        await LeaveAsync(customer, () => customer.Page.GetByRole(AriaRole.Button, new() { Name = "Review and sign" }).ClickAsync());
        await customer.Page.Locator("[data-signature-form]").WaitForAsync();
        await Expect(customer.Page.Locator("#SignerName")).ToHaveValueAsync(SignerName);
        await customer.Page.Locator("#method-typed").CheckAsync();
        await customer.Page.Locator("#TypedName").FillAsync(SignerName);
        await CheckAsync(customer, "bank-debits-sign");
        await customer.Page.Locator("#Agree").CheckAsync();
        await SubmitAsync(customer, "[data-signature-form]");
        await customer.Page.Locator("[data-signature-page='Signed']").WaitForAsync();
        await OpenAsync(customer, accounts);
        await Expect(customer.Page.Locator("[data-bank-account-authorization='Active']")).ToHaveCountAsync(1);
        await CheckAsync(customer, "bank-debits-account-allowed");

        // Staff check the same account again: what the customer allowed waits, and goes on without another signature.
        await SetStatusAsync(bankAccountId, BankAccountStatus.Unverified);
        await OpenAsync(customer, accounts);
        await Expect(item).ToContainTextAsync("The payments you allowed wait until it is verified.");
        await Expect(customer.Page.Locator("[data-bank-account-authorization='Active']")).ToHaveCountAsync(1);
        await CheckAsync(customer, "bank-debits-account-checked-again");
        await OpenAsync(customer, $"account/billing/{account.Kind}/{account.Id}/payment-methods");
        await Expect(customer.Page.Locator("[data-payment-method]")).ToContainTextAsync("Being checked");
        await CheckAsync(customer, "bank-debits-payment-method-suspended");
        await SetStatusAsync(bankAccountId, BankAccountStatus.Verified);
        await OpenAsync(customer, accounts);
        await Expect(customer.Page.Locator("[data-bank-account-authorization='Active']")).ToHaveCountAsync(1);
        await Expect(item).Not.ToContainTextAsync("wait until it is verified");

        // Act and assert 4: the invoice is paid from it, once, and shows as processing.
        await OpenAsync(customer, $"my-invoices/{invoice.ItemId}");
        await LeaveAsync(customer, () => PayButton(customer).ClickAsync());

        var chosen = customer.Page.Locator("input[name='bank-debit-account']");

        if (await chosen.CountAsync() == 0)
        {
            // The checkout asks for details first.
            await LeaveAsync(customer, () => customer.Page.Locator("#checkout-submit").ClickAsync());
        }

        // The radio button itself is hidden under its label.
        await customer.Page.Locator($"label[for='payment-method-{CheckoutBankDebitsConstants.ProviderKey}']").ClickAsync();
        await Expect(chosen).ToBeCheckedAsync();
        await CheckAsync(customer, "bank-debits-checkout");
        await customer.Page.Locator("#checkout-submit").ClickAsync();
        await customer.Page.WaitForURLAsync($"**/my-invoices/{invoice.ItemId}");
        await Expect(customer.Page.Locator("body")).ToContainTextAsync("is being processed");
        await Expect(PayButton(customer)).ToHaveCountAsync(0);
        await CheckAsync(customer, "bank-debits-invoice-processing");

        // Act and assert 5: the store finds the debit and makes the file for its bank.
        await using var store = await _site.OpenAsync(viewport);

        var debit = await FindDebitAsync(invoice.TransactionId);

        Assert.Equal((BankDebitStatus.Created, "CCD"), (debit.Status, debit.SecCode));
        await OpenAsync(store, $"Admin/banking/bank-debits?Search={Uri.EscapeDataString(accountName)}");
        await Expect(store.Page.Locator("body")).ToContainTextAsync("Waiting for a file");
        await CheckAsync(store, "bank-debits-admin-list");
        await OpenAsync(store, $"Admin/banking/bank-debits/details/{debit.ItemId}");
        Assert.DoesNotContain(number, await store.Page.ContentAsync(), StringComparison.Ordinal);
        await Expect(store.Page.Locator("body")).ToContainTextAsync("by " + customerName);
        await CheckAsync(store, "bank-debits-admin-details");

        // An originator with a limit below the debit leaves it out, and the debit says why.
        await OpenAsync(store, "Admin/banking/bank-debits/file");
        await store.Page.Locator("select[name$='OriginatorId']").SelectOptionAsync(new SelectOptionValue { Label = SmallOriginatorName });
        await LeaveAsync(store, () => store.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync());
        await Expect(store.Page.Locator(".validation-summary-errors").First).ToContainTextAsync("may collect in one file");
        await CheckAsync(store, "bank-debits-admin-file-left-out");
        await OpenAsync(store, $"Admin/banking/bank-debits/details/{debit.ItemId}");
        await Expect(store.Page.Locator("body")).ToContainTextAsync("Why it was last left out of a bank file:");
        await CheckAsync(store, "bank-debits-admin-waiting-details");
        await OpenAsync(store, $"Admin/banking/bank-debits?Search={Uri.EscapeDataString(accountName)}");
        await Expect(store.Page.Locator("body")).ToContainTextAsync("last left out of a bank file:");
        await CheckAsync(store, "bank-debits-admin-waiting-list");

        await OpenAsync(store, "Admin/banking/bank-debits/file");
        await store.Page.Locator("select[name$='OriginatorId']").SelectOptionAsync(new SelectOptionValue { Label = OriginatorName });
        await CheckAsync(store, "bank-debits-admin-file");
        await LeaveAsync(store, () => store.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync());
        debit = await FindDebitAsync(invoice.TransactionId);
        Assert.Equal(BankDebitStatus.Batched, debit.Status);

        // Act and assert 6: sent to the bank by a person, and days later it clears.
        await OpenAsync(store, $"Admin/banking/ach-files/details/{debit.Current.FileId}");
        await MarkSentAsync(debit.Current.FileId);
        await RunAsync("BankDebitWorkBackgroundTask");
        await ClearAsync(debit.ItemId);
        await OpenAsync(customer, "my-invoices");
        await Expect(customer.Page.Locator("tr").Filter(new LocatorFilterOptions { HasText = invoice.Number })).ToContainTextAsync("Paid");
        await OpenAsync(store, $"Admin/banking/bank-debits/details/{debit.ItemId}");
        await Expect(store.Page.Locator("body")).ToContainTextAsync("Cleared");
        await CheckAsync(store, "bank-debits-admin-cleared");

        // Act and assert 7: the customer's bank says it was never allowed. The invoice is owed again, the authorization is
        // over, and a person is told.
        await ImportAsync(store, new AchReturnFiles.Line(debit.Current.TraceNumber, "R10", 100_00, IsDebit: true, BankTrace: BankTrace()));

        for (var round = 0; round < 3; round++)
        {
            await RunAsync("BankDebitWorkBackgroundTask");
        }

        await OpenAsync(store, $"Admin/banking/bank-debits/details/{debit.ItemId}");
        await Expect(store.Page.Locator("body")).ToContainTextAsync("the customer did not allow this debit");
        await CheckAsync(store, "bank-debits-admin-returned");
        await LeaveAsync(store, () => store.Page.GetByRole(AriaRole.Button, new() { Name = "Record as reviewed" }).ClickAsync());
        await CheckAsync(store, "bank-debits-admin-review");
        await store.Page.Locator("textarea").First.FillAsync("Called the customer.");
        await LeaveAsync(store, () => store.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync());
        Assert.False((await FindDebitAsync(invoice.TransactionId)).NeedsReview);

        await OpenAsync(customer, $"my-invoices/{invoice.ItemId}");
        await Expect(PayButton(customer)).ToHaveCountAsync(1);
        await CheckAsync(customer, "bank-debits-invoice-returned");
        await OpenAsync(customer, accounts);
        await Expect(customer.Page.Locator("[data-bank-account-authorization='Active']")).ToHaveCountAsync(0);

        // Act and assert 8: a notice of change someone imports by hand corrects the number. The account stays verified for
        // debits, and the pages say that it has to be checked before money goes to it.
        var corrected = Random.Shared.NextInt64(1_000_000_000, 9_999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);

        await ImportAsync(store, new AchReturnFiles.Line(debit.Current.TraceNumber, "C01", 0, CorrectedData: corrected, IsDebit: true, BankTrace: BankTrace()));
        await Expect(store.Page.Locator("body")).ToContainTextAsync("1 notice of change waits to be applied.");
        await OpenAsync(store, $"Admin/banking/ach-returns?Status=Pending&Search={debit.Current.TraceNumber}");

        var apply = store.Page.Locator("a[href*='ach-returns/apply/']");

        if (!await apply.First.IsVisibleAsync())
        {
            await store.Page.Locator(".dropdown, .btn-group, .dropup").Filter(new LocatorFilterOptions { Has = apply }).Last.Locator("[data-bs-toggle='dropdown']").First.ClickAsync();
        }

        await apply.First.ClickAsync();
        await LeaveAsync(store, () => store.Page.Locator(".modal.show #modalOkButton").ClickAsync());
        await Expect(store.Page.Locator("body")).ToContainTextAsync("It is still verified for debits");
        Assert.DoesNotContain(corrected, await store.Page.ContentAsync(), StringComparison.Ordinal);
        await CheckAsync(store, "bank-debits-admin-account-corrected");
        await OpenAccountListAsync(store, $"Bank account ending in {corrected[^4..]}");
        await Expect(store.Page.Locator("body")).ToContainTextAsync("Check before paying");
        await Expect(store.Page.Locator("body")).ToContainTextAsync($"Bank account ending in {corrected[^4..]}");
        await CheckAsync(store, "bank-debits-admin-account-to-check");

        // Act and assert 9: the account is removed.
        await OpenAsync(customer, accounts);
        await LeaveAsync(customer, () => customer.Page.GetByRole(AriaRole.Link, new() { Name = "Remove" }).First.ClickAsync());
        await CheckAsync(customer, "bank-debits-account-remove");
        await LeaveAsync(customer, () => SubmitAsync(customer, "[data-bank-account-remove]"));
        await Expect(item).ToHaveCountAsync(0);
    }

    [Theory]
    [MemberData(nameof(Viewports))]
    public async Task AnotherCustomersBankAccounts_AreNotFound(string viewportName)
    {
        // Arrange
        if (_site.Host is null)
        {
            Assert.Skip("The journey seeds its account in the hosted site.");
        }

        await using var customer = await _site.OpenAsync(Viewport.Named(viewportName), signedIn: false);
        await SetUpAsync();

        var (other, _, _) = await CreateAccountAsync();
        var (_, _, customerName) = await CreateAccountAsync();

        await customer.SignInAsync(customerName, TestSiteLogin.Password);

        // Act
        var response = await customer.GotoAsync($"account/billing/{other.Kind}/{other.Id}/bank-accounts");

        // Assert: refused, whichever way the site says no.
        Assert.False(response?.Ok is true && await customer.Page.GetByText("Add a bank account").CountAsync() > 0);
        customer.ClearProblems();
    }

    private static ILocatorAssertions Expect(ILocator locator)
        => Assertions.Expect(locator);

    private static ILocator PayButton(SitePage page)
        => page.Page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = "Pay this invoice" });

    private static Task SubmitAsync(SitePage page, string form)
        => page.Page.Locator($"{form} button[type='submit']").First.ClickAsync();

    private static async Task FillAccountAsync(SitePage page, string number, string again)
    {
        await page.Page.Locator("#HolderName").FillAsync("Fabrikam Ltd");
        await page.Page.Locator("#RoutingNumber").FillAsync("021000021");
        await page.Page.Locator("#AccountNumber").FillAsync(number);
        await page.Page.Locator("#AccountNumberAgain").FillAsync(again);
    }

    private static string BankTrace()
        => "02100002" + Random.Shared.Next(1_000_000, 9_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static async Task ImportAsync(SitePage store, AchReturnFiles.Line line)
    {
        await OpenAsync(store, "Admin/banking/ach-returns/import");
        await store.Page.Locator("input[type='file']").SetInputFilesAsync(new FilePayload
        {
            Name = "returns.ach",
            MimeType = "text/plain",
            Buffer = Encoding.ASCII.GetBytes(AchReturnFiles.Build(line)),
        });
        await LeaveAsync(store, () => store.Page.Locator(".action-bar-bottom button[type='submit']").First.ClickAsync());
    }

    private static async Task ConfirmAsync(SitePage page, int first, int second)
    {
        await page.Page.Locator("[data-bank-account-confirm] input[name='first']").FillAsync(first.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await page.Page.Locator("[data-bank-account-confirm] input[name='second']").FillAsync(second.ToString(System.Globalization.CultureInfo.InvariantCulture));
        await LeaveAsync(page, () => SubmitAsync(page, "[data-bank-account-confirm]"));
    }

    private static async Task OpenAsync(SitePage page, string path)
    {
        var response = await page.GotoAsync(path);

        Assert.True(response?.Ok, $"{path} answered {response?.Status}.");
    }

    // Other tests leave bank accounts on the site too, so the account may be on a later page of the list.
    private static async Task OpenAccountListAsync(SitePage page, string name)
    {
        for (var number = 1; number <= 20; number++)
        {
            await OpenAsync(page, $"Admin/banking/accounts?pagenum={number}");

            if (await page.Page.GetByText(name).CountAsync() > 0)
            {
                return;
            }
        }

        Assert.Fail($"The list doesn't show {name}.");
    }

    // Does what opens another page, and waits until that page is there: the one before may be idle already.
    private static async Task LeaveAsync(SitePage page, Func<Task> act)
    {
        await page.Page.EvaluateAsync("() => { window.leaving = true; }");
        await act();
        await page.Page.WaitForFunctionAsync("() => !window.leaving && document.readyState === 'complete'");
        await page.Page.WaitForLoadStateAsync(LoadState.NetworkIdle);
    }

    private static async Task CheckAsync(SitePage page, string name)
    {
        var accessibility = await page.CheckAccessibilityAsync();
        var ux = await page.CheckUxAsync();
        await page.ScreenshotAsync(name);

        PageAssert.NoFindings(name, page, accessibility, ux, _upstreamFindings);
    }

    private Task<T> InSiteAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    private Task<bool> SetStatusAsync(string bankAccountId, BankAccountStatus status)
        => InSiteAsync(async services => await services.GetRequiredService<IBankAccountService>().ChangeStatusAsync(
            await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(bankAccountId, TestContext.Current.CancellationToken),
            status,
            "Checked again",
            cancellationToken: TestContext.Current.CancellationToken));

    // The features the journey needs, and the business's originator, once for the run.
    private async Task SetUpAsync()
    {
        await _setUp.WaitAsync(TestContext.Current.CancellationToken);

        try
        {
            if (_isSetUp)
            {
                return;
            }

            await _site.Host.EnableFeaturesAsync(ShellSettings.DefaultShellName, _features);
            await _site.Host.RunRecipeAsync(ShellSettings.DefaultShellName, new JsonObject
            {
                ["name"] = "BankDebitsJourney",
                ["steps"] = new JsonArray(new JsonObject
                {
                    ["name"] = "Themes",
                    ["Site"] = StorefrontTheme,
                }),
            });

            await AddOriginatorAsync(OriginatorName, "900777888", mostPerFile: null);
            await AddOriginatorAsync(SmallOriginatorName, "900777999", mostPerFile: 50m);

            _isSetUp = true;
        }
        finally
        {
            _setUp.Release();
        }
    }

    private async Task AddOriginatorAsync(string name, string accountNumber, decimal? mostPerFile)
    {
        var fundingId = await InSiteAsync(async services =>
        {
            var manager = services.GetRequiredService<IBankAccountManager>();
            var funding = await manager.NewAsync();

            funding.Name = name;
            funding.HolderName = "Contoso Ltd";
            funding.BankName = "First Bank";
            Assert.Empty(services.GetRequiredService<IBankAccountService>().ApplyNumbers(funding, "021000021", accountNumber));
            await manager.CreateAsync(funding);

            return funding.ItemId;
        });

        await InSiteAsync(async services =>
        {
            var manager = services.GetRequiredService<INamedCatalogManager<AchOriginatorProfile>>();
            var profile = await manager.NewAsync();

            profile.Name = name;
            profile.IsEnabled = true;
            profile.BankAccountId = fundingId;
            profile.ImmediateOrigin = "1123456789";
            profile.CompanyName = "CONTOSO LTD";
            profile.CompanyIdentification = "1123456789";
            profile.CompanyEntryDescription = "PAYMENT";
            profile.MaxFileDebits = mostPerFile;

            var validation = await manager.ValidateAsync(profile);

            Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
            await manager.CreateAsync(profile);

            return profile.ItemId;
        });
    }

    private async Task<(PartyRef Account, string AccountName, string CustomerName)> CreateAccountAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var customerName = "banker" + suffix;
        var accountName = "Fabrikam " + suffix;

        var account = await InSiteAsync(async services =>
        {
            var userId = await OrchardTestHost.CreateUserAsync(services, customerName);
            var contentManager = services.GetRequiredService<IContentManager>();
            var contentItem = await contentManager.NewAsync("Account");

            contentItem.DisplayText = accountName;
            contentItem.Apply(new AccountMembersPart
            {
                Members =
                [
                    new AccountMember { UserId = userId, UserName = customerName, Email = customerName + "@example.com", Role = AccountMemberRole.Admin },
                ],
            });

            await contentManager.CreateAsync(contentItem, VersionOptions.Published);

            return new PartyRef(PartyKinds.Account, contentItem.ContentItemId);
        });

        return (account, accountName, customerName);
    }

    private async Task<Invoice> IssueInvoiceAsync(PartyRef account, string accountName)
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var draftId = await InSiteAsync(async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();
            var invoice = await manager.NewAsync(cancellationToken: cancellationToken);

            invoice.Currency = "USD";
            invoice.BillTo = new DocumentParty { Party = account, Contact = new ContactInfo { Name = accountName, Email = "ap@example.com" } };
            invoice.Lines.Add(new DocumentLine { Id = "line-1", Name = "Hosting", Quantity = 1m, UnitPrice = 100m });
            await manager.CreateAsync(invoice, cancellationToken);

            return invoice.ItemId;
        });

        return await InSiteAsync(async services =>
        {
            var issued = await services.GetRequiredService<IInvoiceCommandService>().IssueAsync(draftId, cancellationToken);
            Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

            return issued.Invoice;
        });
    }

    // Sends the two deposits to the bank as the store does, and says what the customer sees on the statement.
    private async Task<(int First, int Second)> SendDepositsAsync(string bankAccountId)
    {
        var (batchId, cents) = await InSiteAsync(async services =>
        {
            var disbursements = services.GetRequiredService<IDisbursementService>();
            var deposits = (await services.GetRequiredService<IDisbursementManager>().GetAllAsync())
                .Where(deposit => deposit.DestinationBankAccountId == bankAccountId && deposit.SourceKind == DisbursementsConstants.AccountCheckSourceKind)
                .ToArray();

            Assert.Equal(2, deposits.Length);

            var today = DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);
            var (batch, problems) = await disbursements.CreateBatchAsync(
                DisbursementsConstants.Providers.Nacha,
                [.. deposits.Select(deposit => deposit.ItemId)],
                services.GetRequiredService<CrestApps.OrchardCore.Ach.Services.IBankingCalendar>().NextBusinessDay(today));

            Assert.Empty(problems);
            Assert.Empty(await disbursements.ReleaseBatchAsync(batch));

            return (batch.ItemId, deposits.Select(deposit => (int)(deposit.Amount * 100m)).ToArray());
        });

        var fileId = await InSiteAsync(async services => (await services.GetRequiredService<IAchFileService>().FindByGroupAsync(DisbursementsConstants.AchOwnerKind, batchId)).ItemId);

        await MarkSentAsync(fileId);

        return (cents[0], cents[1]);
    }

    private async Task MarkSentAsync(string fileId)
    {
        var sent = await InSiteAsync(services => services.GetRequiredService<IAchFileService>().MarkTransmittedAsync(fileId, "pat"));

        Assert.True(sent.Succeeded, sent.Message);
    }

    private Task<BankDebit> FindDebitAsync(string transactionId)
        => InSiteAsync(async services => Assert.Single(await services.GetRequiredService<IBankDebitStore>().GetAllAsync(), debit => debit.Source.Id == transactionId));

    // The days its bank has to return it pass.
    private async Task ClearAsync(string debitId)
    {
        await InSiteAsync(async services =>
        {
            var store = services.GetRequiredService<IBankDebitStore>();
            var debit = await store.ReloadAsync(debitId);

            debit.Current.EffectiveDate = debit.Current.EffectiveDate?.AddDays(-30);
            debit.Current.ClearsOn = debit.Current.ClearsOn?.AddDays(-30);
            await store.UpdateAsync(debit);

            return true;
        });

        await RunAsync("BankDebitClearingBackgroundTask");
        await RunAsync("BankDebitWorkBackgroundTask");
        Assert.Equal(BankDebitStatus.Cleared, (await InSiteAsync(services => services.GetRequiredService<IBankDebitService>().FindAsync(debitId))).Status);
    }

    private Task RunAsync(string task)
        => _site.Host.InTenantAsync(ShellSettings.DefaultShellName, services => services.GetServices<IBackgroundTask>().Single(entry => entry.GetType().Name == task)
            .DoWorkAsync(services, TestContext.Current.CancellationToken));
}
