using CrestApps.Core;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Invoicing.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.ViewModels;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Invoicing.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Transactions.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Drivers;

/// <summary>
/// The Billing card of the agreement editor: how the agreement is collected and, for those who may see invoices, how its
/// billing stands. How it is collected and from when are changed by those who may issue invoices, since either makes money
/// move.
/// </summary>
internal sealed class AgreementBillingDisplayDriver : DisplayDriver<Agreement>
{
    /// <summary>
    /// The name the card's fields are posted under, apart from the other cards'.
    /// </summary>
    internal const string FieldPrefix = "AgreementBilling";

    private const int InvoicesShown = 5;

    private static readonly LocalizationSource _billingSource = LocalizationSource.Create<AgreementBillingDisplayDriver>("Billing");

    private readonly IAgreementBillingService _billing;
    private readonly AgreementPaymentSetup _setup;
    private readonly IInvoiceManager _invoices;
    private readonly IRecurringPlanManager _plans;
    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly IAuthorizationService _authorizationService;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly INotifier _notifier;
    private readonly IServiceProvider _services;

    internal readonly IHtmlLocalizer H;
    internal readonly IStringLocalizer S;

    public AgreementBillingDisplayDriver(
        IAgreementBillingService billing,
        AgreementPaymentSetup setup,
        IInvoiceManager invoices,
        IRecurringPlanManager plans,
        ISiteService siteService,
        IClock clock,
        IAuthorizationService authorizationService,
        IHttpContextAccessor httpContextAccessor,
        INotifier notifier,
        IServiceProvider services,
        IHtmlLocalizer<AgreementBillingDisplayDriver> htmlLocalizer,
        IStringLocalizer<AgreementBillingDisplayDriver> stringLocalizer)
    {
        _billing = billing;
        _setup = setup;
        _invoices = invoices;
        _plans = plans;
        _siteService = siteService;
        _clock = clock;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
        _notifier = notifier;
        _services = services;
        H = htmlLocalizer;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> EditAsync(Agreement agreement, BuildEditorContext context)
    {
        var record = context.IsNew ? null : await _billing.FindAsync(agreement.ItemId);
        var terms = Initialize<AgreementBillingTermsViewModel>("AgreementBillingTerms_Edit", async model =>
        {
            var stored = agreement.TryGet<AgreementBillingTerms>(out var found) ? found : new AgreementBillingTerms();

            model.CollectionMode = stored.CollectionMode;
            model.BillFrom = record?.BillFrom ?? stored.BillFrom;
            model.DefaultCollectionMode = record?.DefaultCollectionMode ?? (await _siteService.GetSettingsAsync<AgreementBillingSettings>()).DefaultCollectionMode;
            model.IsBilled = record?.Charges.Count > 0;
            model.CanChange = await MayChangeAsync();
        }).Location(l => l.Zone("Content", "6").Card(_billingSource, "60"));

        if (record is null)
        {
            return terms;
        }

        return Combine(
            terms,
            Initialize<AgreementBillingStatusViewModel>("AgreementBillingStatus_Edit", model => FillAsync(model, agreement, record))
                .Location(l => l.Zone("Content", "7").Card(_billingSource, "60"))
                .RenderWhen(() => _authorizationService.AuthorizeAsync(_httpContextAccessor.HttpContext?.User, InvoicingPermissions.ViewInvoices)));
    }

    /// <inheritdoc/>
    public override async Task<IDisplayResult> UpdateAsync(Agreement agreement, UpdateEditorContext context)
    {
        var record = context.IsNew ? null : await _billing.FindAsync(agreement.ItemId);
        var terms = agreement.TryGet<AgreementBillingTerms>(out var found) ? found : new AgreementBillingTerms();

        // A field that isn't posted, such as one shown read only, stays as it is.
        var model = new AgreementBillingTermsViewModel { CollectionMode = terms.CollectionMode, BillFrom = record?.BillFrom ?? terms.BillFrom };

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (!await MayChangeAsync())
        {
            // The fields are read only then, so only a permission taken away meanwhile, or a made-up form, posts a change.
            if (model.CollectionMode != terms.CollectionMode || model.BillFrom != (record?.BillFrom ?? terms.BillFrom))
            {
                await _notifier.WarningAsync(H["How the agreement is collected and from when stay as they were: you need permission to issue invoices to change them."]);
            }

            return await EditAsync(agreement, context);
        }

        // Chosen for the account the agreement is saved with (AgreementBillingPartDescriber). Left as it was, it isn't chosen
        // for another account that comes with the same save.
        if (terms.CollectionMode != model.CollectionMode)
        {
            terms.CollectionMode = model.CollectionMode;
            terms.CollectionAccountId = null;
        }

        // The day billing starts from is the site's choice until someone names another, and stays once something is billed.
        if (record is null)
        {
            terms.BillFrom = model.BillFrom;
        }
        else if (record.Charges.Count == 0 && model.BillFrom != record.BillFrom)
        {
            terms.BillFrom = model.BillFrom;
        }

        if (terms.CollectionMode is null && terms.BillFrom is null)
        {
            agreement.Properties?.Remove(nameof(AgreementBillingTerms));
        }
        else
        {
            agreement.Put(terms);
        }

        return await EditAsync(agreement, context);
    }

    /// <inheritdoc/>
    protected override void BuildPrefix(Agreement model, string htmlFieldPrefix)
        => Prefix = string.IsNullOrEmpty(htmlFieldPrefix) ? FieldPrefix : $"{htmlFieldPrefix}.{FieldPrefix}";

    private async Task<bool> MayChangeAsync()
        => _httpContextAccessor.HttpContext?.User is { } user && await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.IssueInvoices);

    internal async ValueTask FillAsync(AgreementBillingStatusViewModel model, Agreement agreement, AgreementBillingRecord record)
    {
        var user = _httpContextAccessor.HttpContext?.User;
        var today = await SiteDates.GetTodayAsync(_siteService, _clock);
        var plans = new List<AgreementBillingPlanViewModel>();

        // What a plan comes to is the price of the recurring lines, which not everyone who sees invoices may see.
        var canSeePrices = user is not null && await _authorizationService.AuthorizeAsync(user, AgreementsPermissions.ViewAgreementFinancials);

        foreach (var (key, planId) in record.Plans)
        {
            var parts = key.Split(':');

            if (parts.Length == 2
                && Enum.TryParse<AdditionFrequency>(parts[0], out var frequency)
                && Enum.TryParse<AdditionTiming>(parts[1], out var timing)
                && await _plans.FindByIdAsync(planId) is { } plan)
            {
                plans.Add(new AgreementBillingPlanViewModel
                {
                    PlanId = plan.ItemId,
                    Frequency = frequency,
                    Timing = timing,
                    Status = plan.Status,
                    NextRunDate = plan.Status == RecurringPlanStatus.Active ? plan.NextRunDate : null,
                    Total = canSeePrices ? plan.Totals?.Total ?? 0 : null,
                    Currency = plan.Currency,
                });
            }
        }

        // Those that stand void, however long ago: what they billed is billed again only when someone asks.
        var voided = new List<Invoice>();

        foreach (var entry in record.Invoices.Where(entry => entry is { IsVoid: true, IsReleased: false }).Reverse())
        {
            if (await _invoices.FindByIdAsync(entry.InvoiceId) is { } invoice)
            {
                voided.Add(invoice);
            }
        }

        var invoices = new List<Invoice>();

        // Asked now too, so an invoice shows as overdue before the next run finds it.
        var isOverdue = record.OverdueSinceUtc is not null;

        foreach (var entry in record.Invoices.AsEnumerable().Reverse().Take(InvoicesShown))
        {
            if (await _invoices.FindByIdAsync(entry.InvoiceId) is { } invoice)
            {
                invoices.Add(invoice);
                isOverdue = isOverdue || await AgreementBillingPayments.IsOverdueAsync(_services, entry, invoice, today, CancellationToken.None);
            }
        }

        var mode = AgreementBillingReader.CollectionModeOf(agreement, record);

        await AddUnchargedAsync(model, agreement, record, mode);
        await AddWaitingAsync(model, agreement);

        model.AgreementId = agreement.ItemId;
        model.AccountId = agreement.AccountId;
        model.CollectionMode = mode;
        model.IsAccountChanged = mode == AgreementCollectionMode.Manual && record.AccountChangedUtc is not null;
        model.BillFrom = record.BillFrom;
        model.Plans = plans;
        model.NextInvoiceDate = plans.Min(plan => plan.NextRunDate);
        model.Invoices = invoices;
        model.IsOverdue = isOverdue;
        model.Problem = record.Problem;
        model.Voided = voided;
        model.Skipped = record.Skipped;
        model.CanAmend = agreement.Status is AgreementStatus.Active or AgreementStatus.Paused or AgreementStatus.Expired;
        model.KeepsPaymentMethods = _services.GetService<ISavedPaymentMethodStore>() is not null;

        // Asked now rather than read from the record, so it clears as soon as a payment method is added.
        model.IsPaymentMethodMissing = mode == AgreementCollectionMode.AutoPay
            && (!AgreementBillingReader.HasEnded(agreement) || record.Invoices.Exists(invoice => !invoice.IsClosed))
            && !await _setup.CanChargeAsync(agreement);
        model.CanOpenPlans = user is not null && await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.ManageRecurringInvoices);
        model.CanBill = user is not null
            && await _authorizationService.AuthorizeAsync(user, AgreementsPermissions.ManageAgreements)
            && await _authorizationService.AuthorizeAsync(user, InvoicingPermissions.IssueInvoices);
    }

    // The open invoices that aren't charged however the agreement is collected, so someone collects them.
    private async Task AddUnchargedAsync(AgreementBillingStatusViewModel model, Agreement agreement, AgreementBillingRecord record, AgreementCollectionMode mode)
    {
        var others = new List<Invoice>();
        var paused = new List<Invoice>();

        foreach (var entry in record.Invoices.Where(entry => !entry.IsClosed).Reverse())
        {
            if (await _invoices.FindByIdAsync(entry.InvoiceId) is not { Status: InvoiceStatus.Open, AmountDue: > 0 } invoice)
            {
                continue;
            }

            if (AgreementInvoiceBuilder.BillsSomeoneElse(invoice, agreement))
            {
                others.Add(invoice);

                continue;
            }

            foreach (var transactionId in mode == AgreementCollectionMode.AutoPay ? AgreementBillingPayments.TransactionsOf(invoice) : [])
            {
                // Scheduled or not, it is charged once the reminders are resumed, unless someone took its charge off.
                if (await _services.GetRequiredService<ITransactionManager>().FindByIdAsync(transactionId) is { OutstandingAmount: > 0 } transaction
                    && (transaction.AutoCharge is not null || entry.ChargeState != AgreementInvoiceChargeState.Left)
                    && await AgreementChargeHold.IsPausedAsync(_services, invoice, transaction))
                {
                    paused.Add(invoice);

                    break;
                }
            }
        }

        model.OtherAccountInvoices = others;
        model.PausedInvoices = paused;
    }

    // Time logged for the days of a renewal that isn't active yet is kept off other invoices (AgreementTimeCoverage), so it
    // is shown where people look: on the agreement that ended.
    private async Task AddWaitingAsync(AgreementBillingStatusViewModel model, Agreement agreement)
    {
        if (string.IsNullOrEmpty(agreement.RenewedById)
            || await _services.GetRequiredService<IAgreementManager>().FindByIdAsync(agreement.RenewedById) is not { Status: AgreementStatus.Draft or AgreementStatus.PendingSignature } renewal)
        {
            return;
        }

        var usage = new List<AgreementUsage>();

        foreach (var provider in _services.GetServices<IAgreementUsageProvider>())
        {
            usage.AddRange(await provider.ListAsync(renewal, AgreementPeriods.StartOfDayUtc(renewal, renewal.StartDate), _clock.UtcNow));
        }

        var minutes = usage.Where(entry => entry.Unit == AgreementUsageUnit.Minutes && AgreementTimeCoverage.CountingOn(renewal, AgreementPeriods.DayOf(renewal, entry.StartUtc)).Count > 0).Sum(entry => entry.Amount);

        if (minutes > 0)
        {
            model.PendingRenewal = renewal;
            model.WaitingHours = minutes / 60m;
        }
    }
}
