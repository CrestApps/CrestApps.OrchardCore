using System.Security.Claims;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Settings;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Expenses.Core.Services;

/// <summary>
/// Checks, prices and converts an expense, puts it on its report, and flags what is outside policy or may be entered twice.
/// </summary>
public sealed class ExpenseItemEditor
{
    private readonly ExpenseReportStore _reports;
    private readonly ExpenseCategoryStore _categories;
    private readonly MileageRateStore _mileageRates;
    private readonly IExpensePolicyEvaluator _policyEvaluator;
    private readonly IExchangeRateService _exchangeRates;
    private readonly ISiteService _siteService;
    private readonly IHttpContextAccessor _httpContextAccessor;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ExpenseItemEditor"/> class.
    /// </summary>
    public ExpenseItemEditor(
        ExpenseReportStore reports,
        ExpenseCategoryStore categories,
        MileageRateStore mileageRates,
        IExpensePolicyEvaluator policyEvaluator,
        IExchangeRateService exchangeRates,
        ISiteService siteService,
        IHttpContextAccessor httpContextAccessor,
        IStringLocalizer<ExpenseItemEditor> stringLocalizer)
    {
        _reports = reports;
        _categories = categories;
        _mileageRates = mileageRates;
        _policyEvaluator = policyEvaluator;
        _exchangeRates = exchangeRates;
        _siteService = siteService;
        _httpContextAccessor = httpContextAccessor;
        S = stringLocalizer;
    }

    /// <summary>
    /// Puts an expense on a report, or replaces the one with its id.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="item">The expense.</param>
    /// <param name="result">Collects why the expense can't be saved.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    public async Task SaveAsync(ExpenseReport report, ExpenseItem item, ExpenseResult result, CancellationToken cancellationToken = default)
    {
        if (await _categories.FindByIdAsync(item.CategoryId, cancellationToken) is not { } category || !category.Enabled)
        {
            result.Fail(S["Choose a category."]);

            return;
        }

        if (item.Date == default)
        {
            result.Fail(S["Enter the day of the expense."]);

            return;
        }

        item.Id ??= IdGenerator.GenerateId();
        item.CategoryName = category.Name;
        item.Description = item.Description?.Trim();
        item.Merchant = string.IsNullOrWhiteSpace(item.Merchant) ? null : item.Merchant.Trim();
        item.Currency = string.IsNullOrWhiteSpace(item.Currency) ? report.Currency : item.Currency.Trim().ToUpperInvariant();
        item.Justification = string.IsNullOrWhiteSpace(item.Justification) ? null : item.Justification.Trim();
        item.Status = ExpenseItemStatus.Pending;

        var mileageRate = category.Kind == ExpenseCategoryKind.Mileage ? await _mileageRates.FindEffectiveAsync(item.Date, cancellationToken) : null;

        var baseCurrency = category.Kind == ExpenseCategoryKind.PerDiem ? await _exchangeRates.GetBaseCurrencyAsync(cancellationToken) ?? report.Currency : null;

        if (!ExpenseCalculator.Price(item, category, mileageRate, baseCurrency))
        {
            result.Fail(category.Kind == ExpenseCategoryKind.Mileage && mileageRate is null
                ? S["No mileage rate is in effect on {0}.", item.Date.ToString("d", System.Globalization.CultureInfo.CurrentCulture)]
                : S["Enter how many {0} the expense covers.", category.Kind == ExpenseCategoryKind.Mileage ? mileageRate.Unit : S["days"].Value]);

            return;
        }

        if (string.IsNullOrEmpty(item.Currency))
        {
            result.Fail(S["Enter the currency of the expense."]);

            return;
        }

        if (item.Billable && string.IsNullOrEmpty(item.AccountId) && string.IsNullOrEmpty(item.AgreementId) && string.IsNullOrEmpty(item.ProjectId))
        {
            result.Fail(S["Choose the customer, agreement or project a billable expense is billed to."]);

            return;
        }

        report.Currency ??= item.Currency;

        // Converted on the day of the expense, not the day it is entered or approved (plan M14 D rule 4).
        if (await _exchangeRates.GetRateAsync(item.Currency, report.Currency, item.Date, cancellationToken) is not { } quote)
        {
            result.Fail(S["No exchange rate from {0} to {1} is known on {2}.", item.Currency, report.Currency, item.Date.ToString("d", System.Globalization.CultureInfo.CurrentCulture)]);

            return;
        }

        ExpenseCalculator.Convert(item, quote.Rate, report.Currency);

        var index = report.Items.FindIndex(existing => string.Equals(existing.Id, item.Id, StringComparison.Ordinal));

        if (index >= 0)
        {
            // What the person can't set is kept.
            var existing = report.Items[index];
            item.ReceiptAttachmentId ??= existing.ReceiptAttachmentId;
            item.BillableItemId = existing.BillableItemId;
            report.Items[index] = item;
        }
        else
        {
            item.BillableItemId = null;
            report.Items.Add(item);
        }

        await FlagAsync(report, item, requester: null, cancellationToken);

        var settings = await _siteService.GetSettingsAsync<ExpenseSettings>();
        var window = Math.Max(0, settings.DuplicateWindowDays);
        var nearby = await _reports.ListItemsByDaysAsync(report.UserId, item.Date.AddDays(-window), item.Date.AddDays(window), cancellationToken);
        item.PossibleDuplicateOf = ExpenseCalculator.FindDuplicate(item, report.ItemId, report.Items, nearby, window);
    }

    /// <summary>
    /// Flags the policies an expense is outside of.
    /// </summary>
    /// <param name="report">The report.</param>
    /// <param name="item">The expense.</param>
    /// <param name="requester">Who enters it, or <see langword="null"/> for the signed-in user.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    public async Task FlagAsync(ExpenseReport report, ExpenseItem item, ClaimsPrincipal requester, CancellationToken cancellationToken = default)
        => item.PolicyFlags = [.. await _policyEvaluator.EvaluateAsync(report, item, RolesOf(report, requester), cancellationToken)];

    // Policies for a role apply when the report's own person is the one signed in; the roles of someone else, such
    // as an administrator entering on their behalf, never widen or narrow them.
    private string[] RolesOf(ExpenseReport report, ClaimsPrincipal user)
    {
        user ??= _httpContextAccessor.HttpContext?.User;

        if (user is null || !string.Equals(user.FindFirstValue(ClaimTypes.NameIdentifier), report.UserId, StringComparison.Ordinal))
        {
            return [];
        }

        return [.. user.FindAll(ClaimTypes.Role).Select(claim => claim.Value)];
    }
}
