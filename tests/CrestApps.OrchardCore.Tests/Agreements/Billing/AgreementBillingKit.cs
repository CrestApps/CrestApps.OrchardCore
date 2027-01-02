using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Models;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Indexes;
using CrestApps.OrchardCore.Agreements.Invoicing.Migrations;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Invoicing;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// Agreements, Invoicing and the bridge between them on one SQLite store, with a clock the test moves and a provider that
/// is played by the invoicing harness.
/// </summary>
internal sealed class AgreementBillingKit : IAsyncDisposable
{
    public const string AccountId = "account-1";

    /// <summary>The morning of 13 November 2026, the day the invoicing harness starts on.</summary>
    public static readonly DateTime Start = new(2026, 11, 13, 15, 0, 0, DateTimeKind.Utc);

    public InvoicingTestHarness Harness { get; private set; }

    public DateTime Now { get; set; } = Start;

    public DateOnly Today => DateOnly.FromDateTime(Now);

    /// <summary>The time zone of the user signed in; the site's is in its settings.</summary>
    public string UserZone { get; set; } = "UTC";

    /// <summary>Whether taking an automatic charge off fails, as while the ledger is busy.</summary>
    public bool RefuseCancel { get; set; }

    /// <summary>Whether scheduling an automatic charge fails, as while the ledger is busy.</summary>
    public bool RefuseSchedule { get; set; }

    /// <summary>What billing observers were told, in order.</summary>
    public List<string> Told { get; } = [];

    /// <summary>The payment issues recorded.</summary>
    public List<PaymentIssue> Issues { get; } = [];

    /// <summary>The usage the quantity source <c>Test</c> gives, or <see langword="null"/> when it can't be read.</summary>
    public decimal? Quantity { get; set; } = 5;

    /// <summary>The time logged under an agreement.</summary>
    public List<(string AgreementId, DateTime StartUtc, double Minutes)> Usage { get; } = [];

    public static async Task<AgreementBillingKit> CreateAsync(AgreementBillingSettings settings = null, Action<IServiceCollection> configure = null, decimal? approvalThreshold = null)
    {
        var kit = new AgreementBillingKit();
        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(() => kit.Now);

        var localClock = new Mock<ILocalClock>();
        localClock.Setup(value => value.GetLocalNowAsync()).ReturnsAsync(() => TimeZoneInfo.ConvertTime(new DateTimeOffset(kit.Now), TimeZoneInfo.FindSystemTimeZoneById(kit.UserZone)));
        localClock.Setup(value => value.GetLocalTimeZoneAsync()).ReturnsAsync(() => Mock.Of<ITimeZone>(zone => zone.TimeZoneId == kit.UserZone));
        localClock.Setup(value => value.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).ReturnsAsync((DateTimeOffset utc) => TimeZoneInfo.ConvertTime(utc, TimeZoneInfo.FindSystemTimeZoneById(kit.UserZone)));
        localClock.Setup(value => value.ConvertToUtcAsync(It.IsAny<DateTime>())).ReturnsAsync((DateTime local) => TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), TimeZoneInfo.FindSystemTimeZoneById(kit.UserZone)));

        var issues = new Mock<IPaymentIssueRecorder>();
        issues.Setup(value => value.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback((PaymentIssue issue, CancellationToken _) => kit.Issues.Add(issue))
            .ReturnsAsync(true);

        var quantities = new Mock<IAdditionQuantitySource>();
        quantities.SetupGet(value => value.Kind).Returns("Test");
        quantities.Setup(value => value.GetQuantityAsync(It.IsAny<Agreement>(), It.IsAny<DateOnly>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => kit.Quantity);

        var usage = new Mock<IAgreementUsageProvider>();
        usage.SetupGet(value => value.Name).Returns("Test");
        usage.Setup(value => value.ListAsync(It.IsAny<Agreement>(), It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Agreement agreement, DateTime from, DateTime to, CancellationToken _) => kit.Usage
                .Where(entry => entry.AgreementId == agreement.ItemId && entry.StartUtc >= from && entry.StartUtc < to)
                .Select(entry => new AgreementUsage { StartUtc = entry.StartUtc, Minutes = entry.Minutes })
                .ToList());

        kit.Harness = await InvoicingTestHarness.CreateAsync(new InvoicingSettings { DefaultCurrency = "USD", ApprovalThreshold = approvalThreshold }, configureServices: services =>
        {
            services.AddSingleton(clock.Object);
            services.AddSingleton(localClock.Object);
            services.AddSingleton(issues.Object);
            services.AddSingleton(quantities.Object);
            services.AddSingleton(usage.Object);
            services.AddAgreementsCore();
            services.AddScoped<ICatalogEntryHandler<AgreementType>, AgreementTypeHandler>();
            services.AddScoped<ICatalogEntryHandler<AgreementAmendment>, AgreementAmendmentHandler>();
            services.AddScoped<ICatalogEntryHandler<Agreement>, AgreementHandler>();
            services.AddScoped<ICatalogEntryHandler<Agreement>, AgreementObserversHandler>();
            services.AddSingleton<INumberSequence, InMemoryNumberSequence>();
            new CrestApps.OrchardCore.Agreements.Invoicing.Startup().ConfigureServices(services);
            services.AddScoped<IAgreementBillingObserver>(_ => new RecordingObserver(kit.Told));

            var charges = services.Last(descriptor => descriptor.ServiceType == typeof(ISavedPaymentMethodChargeService));
            services.AddScoped<ISavedPaymentMethodChargeService>(sp => new RefusingCharges((ISavedPaymentMethodChargeService)charges.ImplementationFactory(sp), kit));
            configure?.Invoke(services);
        });

        await kit.CreateSchemaAsync();
        await kit.SetAsync(settings ?? new AgreementBillingSettings());

        return kit;
    }

    /// <summary>Changes the billing settings.</summary>
    /// <param name="settings">The settings.</param>
    public Task SetAsync(AgreementBillingSettings settings)
        => RunAsync(async services =>
        {
            (await services.GetRequiredService<ISiteService>().GetSiteSettingsAsync()).Put(settings);

            return true;
        });

    /// <summary>Has invoices wait for approval from a total.</summary>
    /// <param name="threshold">The total from which an invoice waits for approval.</param>
    public Task SetApprovalAsync(decimal threshold)
        => RunAsync(async services =>
        {
            // The site keeps the settings it read, so those are the ones to change.
            var site = await services.GetRequiredService<ISiteService>().GetSiteSettingsAsync();
            var settings = await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>();

            settings.ApprovalThreshold = threshold;
            site.Put(settings);

            return true;
        });

    /// <summary>Changes the site's time zone.</summary>
    /// <param name="zone">The time zone.</param>
    public Task SetSiteZoneAsync(string zone)
        => RunAsync(async services =>
        {
            ((SiteSettings)await services.GetRequiredService<ISiteService>().GetSiteSettingsAsync()).TimeZoneId = zone;

            return true;
        });

    /// <summary>Has every invoice due ten days after it is issued, so its automatic charge waits until then.</summary>
    /// <param name="services">The services.</param>
    public static void DueInTenDays(IServiceCollection services)
    {
        var terms = new Mock<IPaymentTermManager>();
        terms.Setup(value => value.FindByIdAsync("ten-days", It.IsAny<CancellationToken>())).ReturnsAsync(new PaymentTerm { ItemId = "ten-days", Name = "10 days" });
        var calculator = new Mock<IPaymentTermCalculator>();
        calculator.Setup(value => value.GetDueDate(It.IsAny<PaymentTerm>(), It.IsAny<DateOnly>())).Returns((PaymentTerm _, DateOnly issued) => issued.AddDays(10));
        services.AddSingleton(terms.Object);
        services.AddSingleton(calculator.Object);
    }

    /// <summary>Tells when what an invoice owes is charged automatically.</summary>
    /// <param name="transactionId">What it owes.</param>
    /// <returns>When, or <see langword="null"/> when it isn't.</returns>
    public async Task<DateTime?> ChargedOnAsync(string transactionId)
        => (await Harness.FindTransactionAsync(transactionId)).AutoCharge?.NextAttemptUtc;

    /// <summary>Makes the automatic charges that are due, as the background task of transactions does.</summary>
    public Task ChargeDueAsync()
        => RunAsync(services => services.GetRequiredService<ISavedPaymentMethodChargeService>().ChargeDueAsync(Now));

    /// <summary>Issues a draft credit note.</summary>
    /// <param name="id">The credit note.</param>
    public async Task IssueCreditNoteAsync(string id)
    {
        var issued = await RunAsync(services => services.GetRequiredService<ICreditNoteCommandService>().IssueAsync(id));

        Assert.True(issued.Succeeded, string.Join(" ", issued.Errors));
    }

    /// <summary>Has an agreement collected in another way, as its editor saves it, and its billing look at it.</summary>
    /// <param name="id">The agreement.</param>
    /// <param name="mode">How.</param>
    /// <returns>What billing it came to.</returns>
    public async Task<AgreementBillingResult> CollectAsync(string id, AgreementCollectionMode mode)
    {
        await ChangeAsync(id, agreement => agreement.Put(new AgreementBillingTerms { CollectionMode = mode }));

        return await SyncAsync(id);
    }

    public Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> work)
        => Harness.InScopeAsync(work);

    /// <summary>Gives the account a default card, or takes it away.</summary>
    /// <param name="has">Whether it has one.</param>
    /// <param name="expires">The year it expires in.</param>
    /// <param name="account">The account, and the end of its card's id.</param>
    public void SetCard(bool has, int expires = 2030, string account = AccountId)
        => Harness.SavedCards
            .Setup(store => store.GetDefaultAsync(new PartyRef(PartyKinds.Account, account), It.IsAny<CancellationToken>()))
            .ReturnsAsync(has
                ? new CustomerPaymentMethod
                {
                    ItemId = account.Replace("account", "card", StringComparison.Ordinal),
                    Owner = new PartyRef(PartyKinds.Account, account),
                    PaymentMethod = new SavedPaymentMethod { ProviderKey = "Stripe", Brand = "Visa", Last4 = "4242", ExpirationMonth = 12, ExpirationYear = expires },
                    IsDefault = true,
                }
                : null);

    /// <summary>Saves an agreement, active unless told otherwise, and tells the observers.</summary>
    /// <param name="configure">What it says.</param>
    /// <param name="tell">Whether the observers are told.</param>
    /// <returns>The agreement.</returns>
    public async Task<Agreement> CreateAgreementAsync(Action<Agreement> configure = null, bool tell = true)
    {
        var agreement = await RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var created = await manager.NewAsync();

            created.Name = "Managed services";
            created.AccountId = AccountId;
            created.Currency = "USD";
            created.Status = AgreementStatus.Active;
            created.StartDate = new DateOnly(2026, 11, 1);
            configure?.Invoke(created);

            // Whatever its first day: what it takes to have such an agreement is tested where it is activated.
            using var asSite = services.GetRequiredService<AgreementChanges>().ActAsSite();
            var validation = await manager.ValidateAsync(created);
            Assert.True(validation.Succeeded, string.Join(" ", validation.Errors.Select(error => error.ErrorMessage)));
            await manager.CreateAsync(created);

            return created;
        });

        if (tell)
        {
            await TellAsync();
        }

        return agreement;
    }

    /// <summary>Changes a stored agreement outside of its commands, as an import does.</summary>
    /// <param name="id">The agreement.</param>
    /// <param name="change">The change.</param>
    public Task ChangeAsync(string id, Action<Agreement> change)
        => RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IAgreementManager>();
            var agreement = await manager.FindByIdAsync(id);
            change(agreement);
            await manager.UpdateAsync(agreement);

            return true;
        });

    /// <summary>Tells the observers of agreements what waits, as the background task does.</summary>
    /// <returns>How many notices were told.</returns>
    public Task<int> TellAsync()
        => RunAsync(services => services.GetRequiredService<AgreementNotices>().TellDueAsync());

    /// <summary>Closes the periods that ended and ends what is past its end, as the hourly task of agreements does.</summary>
    /// <returns>How many agreements changed.</returns>
    public Task<int> RunLifecycleAsync()
        => RunAsync(services => services.GetRequiredService<AgreementLifecycle>().RunAsync());

    public Task<AgreementBillingResult> SyncAsync(string id)
        => RunAsync(services => services.GetRequiredService<IAgreementBillingService>().SyncAsync(id));

    public Task<int> SyncDueAsync()
        => RunAsync(services => services.GetRequiredService<IAgreementBillingService>().SyncDueAsync());

    public Task<AgreementBillingRecord> FindAsync(string id)
        => RunAsync(services => services.GetRequiredService<IAgreementBillingService>().FindAsync(id));

    public Task<Agreement> FindAgreementAsync(string id)
        => RunAsync(services => services.GetRequiredService<IAgreementManager>().FindByIdAsync(id).AsTask());

    public async Task ApplyAsync(string id, AgreementAction action)
    {
        var result = await RunAsync(services => services.GetRequiredService<IAgreementLifecycleService>().ApplyAsync(id, action));

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
    }

    public async Task AmendAsync(string id, Action<Agreement> change, DateOnly? effective = null)
    {
        var result = await RunAsync(services => services.GetRequiredService<IAgreementAmendmentService>().AmendAsync(id, change, "Changed", effective));

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));
    }

    /// <summary>Deletes a draft invoice.</summary>
    /// <param name="id">The invoice.</param>
    public Task DeleteInvoiceAsync(string id)
        => RunAsync(async services =>
        {
            var manager = services.GetRequiredService<IInvoiceManager>();

            return await manager.DeleteAsync(await manager.FindByIdAsync(id));
        });

    /// <summary>Lists every invoice, the oldest first.</summary>
    /// <returns>The invoices.</returns>
    public Task<List<Invoice>> InvoicesAsync()
        => RunAsync(async services => (await services.GetRequiredService<IInvoiceManager>().PageAsync(1, 200, new InvoiceQuery())).Entries
            .OrderBy(invoice => invoice.CreatedUtc)
            .ThenBy(invoice => invoice.ItemId, StringComparer.Ordinal)
            .ToList());

    public Task<List<CreditNote>> CreditNotesAsync(string invoiceId)
        => RunAsync(async services => (await services.GetRequiredService<ICreditNoteStore>().ListByInvoiceAsync(invoiceId)).ToList());

    public Task<RecurringPlan> FindPlanAsync(string id)
        => RunAsync(services => services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(id).AsTask());

    /// <summary>Gives the only plan of an agreement.</summary>
    /// <param name="agreementId">The agreement.</param>
    /// <returns>The plan.</returns>
    public async Task<RecurringPlan> PlanOfAsync(string agreementId)
        => await FindPlanAsync(Assert.Single((await FindAsync(agreementId)).Plans).Value);

    public static AgreementAddition Line(string id = "support", decimal price = 300m, decimal quantity = 1, AdditionFrequency frequency = AdditionFrequency.Month, AdditionTiming timing = AdditionTiming.Advance, AdditionProRata proRata = AdditionProRata.Daily)
        => new() { Id = id, Description = id, Quantity = quantity, UnitPrice = price, Frequency = frequency, Timing = timing, ProRata = proRata };

    public static AgreementClosedPeriod Closed(string agreementId, DateOnly start, DateOnly end, decimal overage, decimal? rate = 120m, bool isHistory = false)
        => new()
        {
            Id = $"{agreementId}:h:{start:yyyy-MM-dd}",
            EntitlementId = "h",
            EntitlementName = "Support hours",
            Kind = EntitlementKind.Hours,
            Start = start,
            End = end,
            Allowance = 600,
            Used = 600 + overage,
            Overage = overage,
            OverageRate = rate,
            Currency = "USD",
            IsHistory = isHistory,
            ClosedUtc = Start,
        };

    public ValueTask DisposeAsync()
        => Harness.DisposeAsync();

    private Task<bool> CreateSchemaAsync()
        => RunAsync(async services =>
        {
            var store = services.GetRequiredService<IStore>();

            store.RegisterIndexes(
                [
                    new AgreementIndexProvider(),
                    new AgreementTypeIndexProvider(),
                    new AgreementCoverageIndexProvider(),
                    new AgreementAmendmentIndexProvider(),
                    new AgreementBillingIndexProvider(),
                    new LeasedWorkItemIndexProvider<AgreementNotice>(AgreementsConstants.CollectionName),
                ],
                AgreementsConstants.CollectionName);
            await store.InitializeCollectionAsync(AgreementsConstants.CollectionName);

            await using var connection = store.Configuration.ConnectionFactory.CreateConnection();
            await connection.OpenAsync();
            await using var transaction = await connection.BeginTransactionAsync();
            var schema = new SchemaBuilder(store.Configuration, transaction);
            await AgreementsIndexSchema.CreateAsync(schema);
            await new AgreementBillingMigrations { SchemaBuilder = schema }.CreateAsync();
            await transaction.CommitAsync();

            return true;
        });

    private sealed class RefusingCharges : ISavedPaymentMethodChargeService
    {
        private readonly ISavedPaymentMethodChargeService _inner;
        private readonly AgreementBillingKit _kit;

        public RefusingCharges(ISavedPaymentMethodChargeService inner, AgreementBillingKit kit)
        {
            _inner = inner;
            _kit = kit;
        }

        public Task<SavedPaymentMethodChargeResult> ScheduleAsync(string transactionId, string savedPaymentMethodId, DateTime chargeOnUtc, CancellationToken cancellationToken = default)
            => _kit.RefuseSchedule ? Task.FromResult(new SavedPaymentMethodChargeResult().Fail("The transaction is busy.")) : _inner.ScheduleAsync(transactionId, savedPaymentMethodId, chargeOnUtc, cancellationToken);

        public Task<SavedPaymentMethodChargeResult> ScheduleAsync(SavedPaymentMethodChargeRequest request, CancellationToken cancellationToken = default)
            => _inner.ScheduleAsync(request, cancellationToken);

        public Task<SavedPaymentMethodChargeResult> ChargeAsync(string transactionId, CancellationToken cancellationToken = default)
            => _inner.ChargeAsync(transactionId, cancellationToken);

        public Task<int> ChargeDueAsync(DateTime utcNow, CancellationToken cancellationToken = default)
            => _inner.ChargeDueAsync(utcNow, cancellationToken);

        public Task<SavedPaymentMethodChargeResult> CancelAsync(string transactionId, CancellationToken cancellationToken = default)
            => _kit.RefuseCancel ? Task.FromResult(new SavedPaymentMethodChargeResult().Fail("The transaction is busy.")) : _inner.CancelAsync(transactionId, cancellationToken);
    }

    private sealed class RecordingObserver : IAgreementBillingObserver
    {
        private readonly List<string> _told;

        public RecordingObserver(List<string> told)
        {
            _told = told;
        }

        public Task OnPaymentSetupMissingAsync(Agreement agreement, AgreementBillingRecord billing, CancellationToken cancellationToken = default)
            => Add("Missing");

        public Task OnPaymentSetupCompletedAsync(Agreement agreement, AgreementBillingRecord billing, CancellationToken cancellationToken = default)
            => Add("Completed");

        public Task OnOverdueAsync(Agreement agreement, AgreementBillingRecord billing, string invoiceId, CancellationToken cancellationToken = default)
            => Add("Overdue");

        public Task OnPaymentsCurrentAsync(Agreement agreement, AgreementBillingRecord billing, CancellationToken cancellationToken = default)
            => Add("Current");

        private Task Add(string what)
        {
            _told.Add(what);

            return Task.CompletedTask;
        }
    }
}
