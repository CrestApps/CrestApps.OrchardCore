using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Accounts;
using CrestApps.OrchardCore.Banking.AchOrigination.Models;
using CrestApps.OrchardCore.Banking.Models;
using CrestApps.OrchardCore.Banking.Services;
using CrestApps.OrchardCore.Checkout.BankDebits;
using CrestApps.OrchardCore.Checkout.BankDebits.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PaymentAuthorizations;
using CrestApps.OrchardCore.PaymentAuthorizations.Models;
using CrestApps.OrchardCore.PaymentAuthorizations.Services;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Testing;
using CrestApps.OrchardCore.Transactions;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.BackgroundTasks;
using OrchardCore.ContentManagement;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// A site where accounts pay their invoices from bank accounts, by files for the business's bank. A test moves the time and
/// runs the background tasks.
/// </summary>
public sealed class BankDebitsFixture : IAsyncLifetime
{
    private static readonly string[] _features =
    [
        UsersConstants.Feature.Account,
        AccountsConstants.MembersFeature,
        InvoicingConstants.Features.Area,
        InvoicingConstants.Features.Collections,
        CheckoutBankDebitsConstants.Features.Area,
        TransactionsConstants.Features.Receipts,
    ];

    private OrchardTestHost _host;

    /// <summary>
    /// Gets the clock of the site.
    /// </summary>
    public MovingClock Clock { get; } = new();

    /// <summary>
    /// Gets what the site told its customers.
    /// </summary>
    public CustomerMessageRecorder Messages { get; } = new();

    /// <summary>
    /// Gets the ID of the business's ACH originator.
    /// </summary>
    public string OriginatorId { get; private set; }

    public async ValueTask InitializeAsync()
    {
        _host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(BankDebitsFixture).Assembly,
            Name = "bank-debits",
            RunBackgroundTasks = false,
            ConfigureOrchard = builder => builder.ConfigureServices(services => services
                .AddSingleton<IClock>(Clock)
                .AddSingleton<ICustomerOwnerNotifier>(Messages), order: int.MaxValue),
        });

        await _host.SetupTenantAsync(ShellSettings.DefaultShellName, OrchardTestHost.BlankRecipe, _features);

        // The originator is saved in a request of its own, as its page does.
        var fundingId = await InTenantAsync(async services => (await AddAccountAsync(services, "Operating account", "900111222", default)).ItemId);

        OriginatorId = await InTenantAsync(async services =>
        {
            var manager = services.GetRequiredService<INamedCatalogManager<AchOriginatorProfile>>();
            var profile = await manager.NewAsync();

            profile.Name = "Operating account";
            profile.IsEnabled = true;
            profile.BankAccountId = fundingId;
            profile.ImmediateOrigin = "1123456789";
            profile.CompanyName = "CONTOSO LTD";
            profile.CompanyIdentification = "1123456789";
            profile.CompanyEntryDescription = "PAYMENT";
            Assert.True((await manager.ValidateAsync(profile)).Succeeded);
            await manager.CreateAsync(profile);

            return profile.ItemId;
        });
    }

    public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    public Task InTenantAsync(Func<IServiceProvider, Task> operation)
        => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

    /// <summary>
    /// Runs a background task of the site once, by the name of its class.
    /// </summary>
    public Task RunTaskAsync(string name)
        => InTenantAsync(services => services.GetServices<IBackgroundTask>().Single(task => task.GetType().Name == name)
            .DoWorkAsync(services, TestContext.Current.CancellationToken));

    /// <summary>
    /// Adds a bank account that is not verified, in a request of its own, and returns its ID.
    /// </summary>
    public Task<string> AddAccountAsync(string name, string number, PartyRef owner)
        => InTenantAsync(async services => (await AddAccountAsync(services, name, number, owner)).ItemId);

    /// <summary>
    /// Issues an invoice of 100 USD to a new account that has a verified bank account and signed that it may be debited, and
    /// schedules its charge.
    /// </summary>
    public async Task<BankInvoice> IssueInvoiceAsync()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var name = "Fabrikam " + Guid.NewGuid().ToString("N")[..8];
        var number = Random.Shared.NextInt64(1_000_000_000, 9_999_999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);

        var account = await InTenantAsync(async services =>
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var contentItem = await contentManager.NewAsync("Account");
            contentItem.DisplayText = name;
            await contentManager.CreateAsync(contentItem, VersionOptions.Published);

            return new PartyRef(PartyKinds.Account, contentItem.ContentItemId);
        });

        var bankAccountId = await InTenantAsync(async services => (await AddAccountAsync(services, "Checking", number, account)).ItemId);

        // Verified in a later request: the payment method appears by itself.
        await InTenantAsync(async services =>
        {
            var bankAccount = await services.GetRequiredService<IBankAccountManager>().FindByIdAsync(bankAccountId, cancellationToken);

            Assert.True(await services.GetRequiredService<IBankAccountService>().ChangeStatusAsync(bankAccount, BankAccountStatus.Verified, "Called the bank", cancellationToken: cancellationToken));
        });

        var method = Assert.Single(await InTenantAsync(services => services.GetRequiredService<ISavedPaymentMethodStore>().ListAsync(account, cancellationToken)));
        var authorizationId = await AuthorizeAsync(account, name, method.ItemId, number[^4..]);

        var draftId = await InTenantAsync(async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();
            var invoice = await manager.NewAsync(cancellationToken: cancellationToken);

            invoice.Currency = "USD";
            var today = DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);

            invoice.IssueDate = today;
            invoice.DueDate = today.AddDays(60);
            invoice.BillTo = new DocumentParty { Party = account, Contact = new() { Name = name, Email = "ap@example.com" } };
            invoice.Lines.Add(new DocumentLine { Id = "line-1", Name = "Consulting", Quantity = 2m, UnitPrice = 50m });
            await manager.CreateAsync(invoice, cancellationToken);

            return invoice.ItemId;
        });

        var transactionId = await InTenantAsync(async services =>
        {
            var issued = await services.GetRequiredService<IInvoiceCommandService>().IssueAsync(draftId, cancellationToken);
            Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));

            return issued.Invoice.TransactionId;
        });

        await InTenantAsync(async services =>
        {
            var scheduled = await services.GetRequiredService<ISavedPaymentMethodChargeService>().ScheduleAsync(transactionId, null, Clock.UtcNow.AddMinutes(-1), cancellationToken);
            Assert.True(scheduled.Succeeded, string.Join(" ", scheduled.Errors));
        });

        return new BankInvoice(draftId, transactionId, bankAccountId, authorizationId);
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null)
        {
            await _host.DisposeAsync();
        }
    }

    /// <summary>
    /// Has a payer sign an authorization for one of their payment methods, and returns its ID.
    /// </summary>
    public async Task<string> AuthorizeAsync(PartyRef payer, string payerName, string methodId, string last4, PaymentAuthorizationFrequency frequency = PaymentAuthorizationFrequency.AsNeeded)
    {
        var requested = await InTenantAsync(services => services.GetRequiredService<IPaymentAuthorizationService>().RequestAsync(new PaymentAuthorizationCreate
        {
            Payer = payer,
            PayerName = payerName,
            Rail = PaymentAuthorizationsConstants.Rails.BankDebit,
            MethodReference = methodId,
            MethodLabel = "Bank account",
            Last4 = last4,
            HolderType = BankAccountHolderType.Business,
            Scope = new PaymentAuthorizationScope
            {
                SourceScope = PaymentAuthorizationSourceScope.Any,
                Frequency = frequency,
                MaxChargesPerPeriod = 1,
                MaxAmount = 500m,
                Currency = "USD",
            },
            SignerName = "Pat Payer",
            SignerEmail = "ap@example.com",
        }, TestContext.Current.CancellationToken));

        Assert.True(requested.Succeeded, string.Join(" ", requested.Errors));

        var token = await InTenantAsync(async services => services.GetRequiredService<SignatureLinks>().CreateToken(
            await services.GetRequiredService<ISignatureRequestService>().FindAsync(requested.Authorization.SignatureRequestId, TestContext.Current.CancellationToken)));

        await InTenantAsync(async services =>
        {
            var signed = await services.GetRequiredService<ISignatureRequestService>().SignAsync(token, new SignatureSubmission
            {
                SignerName = "Pat Payer",
                Method = AssentMethod.Typed,
                TypedName = "Pat Payer",
                Agreed = true,
                UserAgent = "BankDebitsTests/1.0",
            }, TestContext.Current.CancellationToken);

            Assert.True(signed.Succeeded, string.Join(" ", signed.Errors));
        });

        return requested.Authorization.ItemId;
    }

    public static async Task<BankAccount> AddAccountAsync(IServiceProvider services, string name, string number, PartyRef owner)
    {
        var manager = services.GetRequiredService<IBankAccountManager>();
        var account = await manager.NewAsync();

        account.Name = name;
        account.HolderName = owner.IsEmpty ? "Contoso Ltd" : "Fabrikam Ltd";
        account.Owner = owner;
        account.BankName = "First Bank";
        Assert.Empty(services.GetRequiredService<IBankAccountService>().ApplyNumbers(account, "021000021", number));

        if (!owner.IsEmpty)
        {
            account.Put(new BankPaymentAccount { Owner = owner, WasAddedToPay = true });
        }

        await manager.CreateAsync(account);

        return account;
    }
}

/// <summary>
/// An invoice of one test, with the bank account and the authorization it is paid with.
/// </summary>
public sealed record BankInvoice(string InvoiceId, string TransactionId, string BankAccountId, string AuthorizationId);

/// <summary>
/// The real clock, moved ahead by a test.
/// </summary>
public sealed class MovingClock : IClock
{
    private readonly Clock _clock = new();

    /// <summary>
    /// Gets or sets how far ahead it is.
    /// </summary>
    public TimeSpan Ahead { get; set; }

    public DateTime UtcNow => _clock.UtcNow + Ahead;

    public ITimeZone[] GetTimeZones() => _clock.GetTimeZones();

    public ITimeZone GetTimeZone(string timeZoneId) => _clock.GetTimeZone(timeZoneId);

    public ITimeZone GetSystemTimeZone() => _clock.GetSystemTimeZone();

    public DateTimeOffset ConvertToTimeZone(DateTimeOffset dateTimeOffset, ITimeZone timeZone) => _clock.ConvertToTimeZone(dateTimeOffset, timeZone);
}
