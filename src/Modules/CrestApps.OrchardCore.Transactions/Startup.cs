using CrestApps.OrchardCore.BusinessDocuments;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Handlers;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Commerce.Core;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.Customers.Core;
using CrestApps.OrchardCore.Customers.PersonalData;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Receipts.Core;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Transactions.Core;
using CrestApps.OrchardCore.Transactions.Core.Indexes;
using CrestApps.OrchardCore.Transactions.Core.Models;
using CrestApps.OrchardCore.Transactions.Core.Services;
using CrestApps.OrchardCore.Transactions.Drivers;
using CrestApps.OrchardCore.Transactions.Jobs;
using CrestApps.OrchardCore.Transactions.Migrations;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Navigation;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.Transactions.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Security.Permissions;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Transactions;

/// <summary>
/// Registers the provider-agnostic transaction ledger, its report and management screens, and permissions.
/// </summary>
public sealed class Startup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;

    /// <summary>
    /// Initializes a new instance of the <see cref="Startup"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The tenant configuration the customer pages options are read from.</param>
    public Startup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();

        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(TransactionsConstants.CollectionName));

        services
            .AddTransactionsCore()
            .AddCustomersCore()
            .AddDataMigration<TransactionMigrations>()
            .AddIndexProvider<TransactionIndexProvider>()
            .AddIndexNumberReading()
            .AddIndexProvider<PartyCollectionSettingsIndexProvider>();

        // The ledger travels between sites in the Transactions recipe step.
        services.AddRecipeExecutionStep<CrestApps.OrchardCore.Transactions.Recipes.TransactionLedgerRecipeStep>();

        services.AddRecordSource<TransactionRecordSource>();

        services
            .AddNavigationProvider<TransactionsAdminMenu>()
            .AddNavigationProvider<TransactionsAccountMenu>()
            .AddPermissionProvider<TransactionsPermissionProvider>();

        services.AddSignedLinks();
        services.AddScoped<ITransactionPayLinkService, TransactionPayLinkService>();
        services.AddScoped<TransactionDisplayText>();
        services.AddScoped<ITransactionCommandService, DefaultTransactionCommandService>();
        services.AddScoped<ISavedPaymentMethodChargeService, DefaultSavedPaymentMethodChargeService>();
        services.AddScoped<IPaymentsInFlight, PaymentsInFlight>();
        services.AddScoped<TransactionsBeingCharged>();
        services.Configure<PaymentFailureRetryOptions>(options =>
        {
            // Charging these again can't work, so the payer is asked for another payment method at once.
            options.RetryDays[PaymentFailureKinds.MethodInvalid] = [];
            options.RetryDays[PaymentFailureKinds.AuthorizationRevoked] = [];

            // The payer is asked to pay, with whatever they like.
            options.RetryDays[PaymentFailureKinds.NotRepeatable] = [];
        });

        // The rows of the transactions report and of the customer's own statement.
        services
            .AddDisplayDriver<Transaction, TransactionDisplayDriver>()
            .AddDisplayDriver<Transaction, TransactionDetailDisplayDriver>()
            .AddDisplayDriver<CustomerTransaction, CustomerTransactionDisplayDriver>();
        services.AddScoped<IPaymentRefundHandler, TransactionRefundHandler>();

        // The customer pages in the admin and in the site theme, and the links to them sent in messages.
        services.Configure<TransactionCustomerPagesOptions>(_shellConfiguration.GetSection(TransactionsConstants.CustomerPagesConfigurationSection));
        services.AddScoped<ITransactionCustomerPageService, TransactionCustomerPageService>();
        services.AddScoped<ITransactionCustomerLinkService, TransactionCustomerLinkService>();
        services.AddScoped<ICommercePersonalDataContributor, TransactionPersonalDataContributor>();
    }
}

/// <summary>
/// Wires the online settlement path so a checkout that references a transaction settles it automatically.
/// </summary>
[RequireFeatures(CheckoutConstants.Features.Area)]
public sealed class CheckoutStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ICheckoutHandler, TransactionSettlementCheckoutHandler>();
        // The gate that only looks runs before the one that leaves a hold on the transaction.
        services.AddScoped<ICheckoutPaymentGate, PaymentInFlightGate>();
        services.AddScoped<ICheckoutPaymentGate, TransactionSettlementPaymentGate>();
        services.AddScoped<IPaymentEvent, TransactionPaymentReturnedHandler>();
        services.AddNavigationProvider<PaymentLedgerAdminMenu>();

        // The rows of the payments and refunds ledgers.
        services
            .AddDisplayDriver<PaymentAttempt, PaymentAttemptDisplayDriver>()
            .AddDisplayDriver<PaymentRefund, PaymentRefundDisplayDriver>()
            .AddDisplayDriver<PaymentIssue, PaymentIssueDisplayDriver>()
            .AddDisplayDriver<RefundRequestViewModel, RefundRequestDisplayDriver>();
        services.AddScoped<ICommercePersonalDataContributor, TransactionSettlementPersonalDataContributor>();
    }
}

/// <summary>
/// Registers the opt-in reminder pipeline that delivers outstanding-payment reminders through the
/// notification system so each reminder honors the owner's channel preference rather than assuming email.
/// </summary>
[Feature(TransactionsConstants.Features.Notification)]
public sealed class NotificationStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ITransactionReminderService, DefaultTransactionReminderService>();
        services.AddCommerceEmailSender()
            .AddCommerceEmailKind(TransactionEmailKinds.PaymentReminder, LocalizationSource.Create<NotificationStartup>("Payment reminder"), LocalizationSource.Create<NotificationStartup>("{{ Transaction }}: the transaction, such as {{ Transaction.Title }}; {{ PayUrl }}, {{ DocumentUrl }}, {{ DocumentNumber }}, {{ AmountDue }} and {{ DueDate }}."))
            .AddCommerceEmailKind(TransactionEmailKinds.PaymentRequest, LocalizationSource.Create<NotificationStartup>("Payment request (the first notice of a debt)"), LocalizationSource.Create<NotificationStartup>("{{ Transaction }}: the transaction, such as {{ Transaction.Title }}; {{ PayUrl }}, {{ DocumentUrl }}, {{ DocumentNumber }}, {{ AmountDue }} and {{ DueDate }}."));

        services
            .AddSiteDisplayDriver<TransactionReminderSettingsDisplayDriver>()
            .AddNavigationProvider<TransactionReminderSettingsAdminMenu>();

        // Lets a role that holds only the transaction settings permission open Settings > Commerce > Transactions.
        services.AddSiteSettingsPermission(TransactionsConstants.SettingsGroupId, TransactionsPermissions.ManageTransactionSettings);

        services.AddJob<TransactionReminderJob>(TransactionReminderJob.Name, TransactionReminderJob.Describe)
            .ReplaceBackgroundTask(TransactionReminderJob.Name, "CrestApps.OrchardCore.Transactions.Tasks.TransactionReminderBackgroundTask");
        services.AddJob<SavedPaymentMethodChargeJob>(SavedPaymentMethodChargeJob.Name, SavedPaymentMethodChargeJob.Describe)
            .ReplaceBackgroundTask(SavedPaymentMethodChargeJob.Name, "CrestApps.OrchardCore.Transactions.Tasks.SavedPaymentMethodChargeBackgroundTask");
    }
}

/// <summary>
/// Registers the printable receipt of every payment and the printable payment request (invoice) of a transaction, whenever the
/// Receipts module is enabled too, and the payment request as a business document kind with its own template. They only
/// show what the ledger already holds, so they need no opt-in.
/// </summary>
[RequireFeatures(ReceiptsConstants.Feature.Area)]
public sealed class ReceiptPagesStartup : StartupBase
{
    private static readonly LocalizationSource _paymentRequestKindTitle = LocalizationSource.Create<ReceiptPagesStartup>("Payment requests");

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ITransactionReceiptBuilder, TransactionReceiptBuilder>();
        services.AddScoped<ITransactionInvoiceBuilder, TransactionInvoiceBuilder>();
        services.AddBusinessDocumentKind(TransactionsConstants.BusinessDocumentKinds.PaymentRequest, _paymentRequestKindTitle);
    }
}

/// <summary>
/// Sends the customer a numbered receipt after every payment applied to a transaction, and a notice after every
/// refund. It messages customers, so it is a feature of its own that a site turns on deliberately.
/// </summary>
[Feature(TransactionsConstants.Features.Receipts)]
public sealed class ReceiptsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<PaymentReceiptTransactionPaymentHandler>();
        services.AddCommerceEmailSender()
            .AddCommerceEmailKind(TransactionEmailKinds.PaymentReceipt, LocalizationSource.Create<ReceiptsStartup>("Payment receipt"), LocalizationSource.Create<ReceiptsStartup>("{{ Transaction }}: the transaction, such as {{ Transaction.Title }}."))
            .AddCommerceEmailKind(TransactionEmailKinds.Refund, LocalizationSource.Create<ReceiptsStartup>("Refund"), LocalizationSource.Create<ReceiptsStartup>("{{ Transaction }}: the transaction, such as {{ Transaction.Title }}."));
        services.AddScoped<ITransactionPaymentHandler>(sp => sp.GetRequiredService<PaymentReceiptTransactionPaymentHandler>());
        services.AddScoped<IPaymentRefundHandler>(sp => sp.GetRequiredService<PaymentReceiptTransactionPaymentHandler>());
    }
}
