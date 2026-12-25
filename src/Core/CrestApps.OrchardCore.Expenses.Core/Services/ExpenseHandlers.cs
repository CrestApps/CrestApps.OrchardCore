using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Expenses.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses.Core.Services;

/// <summary>
/// Stamps expense categories and checks them: a name, and no negative amount. The editor, recipes and services go
/// through it alike.
/// </summary>
internal sealed class ExpenseCategoryHandler : AuditedCatalogEntryHandlerBase<ExpenseCategory>
{
    internal readonly IStringLocalizer S;

    public ExpenseCategoryHandler(IHttpContextAccessor httpContextAccessor, IClock clock, IStringLocalizer<ExpenseCategoryHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        S = stringLocalizer;
    }

    public override Task ValidatingAsync(ValidatingContext<ExpenseCategory> context, CancellationToken cancellationToken = default)
    {
        var category = context.Model;

        category.Name = category.Name?.Trim();
        category.GlCode = string.IsNullOrWhiteSpace(category.GlCode) ? null : category.GlCode.Trim();

        if (string.IsNullOrEmpty(category.Name))
        {
            context.Result.Fail(new ValidationResult(S["Enter a name."], [nameof(ExpenseCategory.Name)]));
        }

        if (category.ReceiptRequiredAbove < 0 || category.DailyAllowance < 0 || category.MarkupPercent < 0)
        {
            context.Result.Fail(new ValidationResult(S["Amounts can't be negative."], [nameof(ExpenseCategory.DailyAllowance)]));
        }

        if (category.Kind == ExpenseCategoryKind.PerDiem && category.DailyAllowance is not > 0)
        {
            context.Result.Fail(new ValidationResult(S["A per diem category needs a daily allowance."], [nameof(ExpenseCategory.DailyAllowance)]));
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Stamps expense policies and checks them: a name, no negative limit and three-letter currencies.
/// </summary>
internal sealed class ExpensePolicyHandler : AuditedCatalogEntryHandlerBase<ExpensePolicy>
{
    internal readonly IStringLocalizer S;

    public ExpensePolicyHandler(IHttpContextAccessor httpContextAccessor, IClock clock, IStringLocalizer<ExpensePolicyHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        S = stringLocalizer;
    }

    public override Task ValidatingAsync(ValidatingContext<ExpensePolicy> context, CancellationToken cancellationToken = default)
    {
        var policy = context.Model;

        policy.Name = policy.Name?.Trim();
        policy.CategoryId = string.IsNullOrWhiteSpace(policy.CategoryId) ? null : policy.CategoryId;
        policy.RoleNames = [.. (policy.RoleNames ?? []).Where(role => !string.IsNullOrWhiteSpace(role)).Select(role => role.Trim()).Distinct(StringComparer.OrdinalIgnoreCase)];
        policy.AllowedCurrencies = [.. (policy.AllowedCurrencies ?? []).Where(code => !string.IsNullOrWhiteSpace(code)).Select(code => code.Trim().ToUpperInvariant()).Distinct(StringComparer.Ordinal)];

        if (string.IsNullOrEmpty(policy.Name))
        {
            context.Result.Fail(new ValidationResult(S["Enter a name."], [nameof(ExpensePolicy.Name)]));
        }

        if (policy.LimitPerItem < 0 || policy.LimitPerDay < 0 || policy.ReceiptRequiredAbove < 0)
        {
            context.Result.Fail(new ValidationResult(S["Limits can't be negative."], [nameof(ExpensePolicy.LimitPerItem)]));
        }

        if (policy.AllowedCurrencies.Any(code => code.Length != 3))
        {
            context.Result.Fail(new ValidationResult(S["Enter currencies as three-letter codes, such as USD."], [nameof(ExpensePolicy.AllowedCurrencies)]));
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Stamps mileage rates and checks them: a name, a positive rate, a unit and a three-letter currency.
/// </summary>
internal sealed class MileageRateHandler : AuditedCatalogEntryHandlerBase<MileageRate>
{
    internal readonly IStringLocalizer S;

    public MileageRateHandler(IHttpContextAccessor httpContextAccessor, IClock clock, IStringLocalizer<MileageRateHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        S = stringLocalizer;
    }

    public override Task ValidatingAsync(ValidatingContext<MileageRate> context, CancellationToken cancellationToken = default)
    {
        var rate = context.Model;

        rate.Name = rate.Name?.Trim();
        rate.Unit = string.IsNullOrWhiteSpace(rate.Unit) ? "km" : rate.Unit.Trim();
        rate.Currency = rate.Currency?.Trim().ToUpperInvariant();

        if (string.IsNullOrEmpty(rate.Name))
        {
            context.Result.Fail(new ValidationResult(S["Enter a name."], [nameof(MileageRate.Name)]));
        }

        if (rate.RatePerUnit <= 0)
        {
            context.Result.Fail(new ValidationResult(S["Enter a rate above zero."], [nameof(MileageRate.RatePerUnit)]));
        }

        if (rate.Currency is not { Length: 3 })
        {
            context.Result.Fail(new ValidationResult(S["Enter the currency as a three-letter code, such as USD."], [nameof(MileageRate.Currency)]));
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Stamps expense reports and checks them: a person and a title, items with ids, days and no negative amount.
/// </summary>
internal sealed class ExpenseReportHandler : AuditedCatalogEntryHandlerBase<ExpenseReport>
{
    internal readonly IStringLocalizer S;

    public ExpenseReportHandler(IHttpContextAccessor httpContextAccessor, IClock clock, IStringLocalizer<ExpenseReportHandler> stringLocalizer)
        : base(httpContextAccessor, clock)
    {
        S = stringLocalizer;
    }

    public override Task ValidatingAsync(ValidatingContext<ExpenseReport> context, CancellationToken cancellationToken = default)
    {
        var report = context.Model;

        report.Title = report.Title?.Trim();
        report.Items ??= [];

        if (string.IsNullOrEmpty(report.UserId))
        {
            context.Result.Fail(new ValidationResult(S["An expense report needs the person who spent the money."], [nameof(ExpenseReport.UserId)]));
        }

        if (string.IsNullOrEmpty(report.Title))
        {
            context.Result.Fail(new ValidationResult(S["Enter a title."], [nameof(ExpenseReport.Title)]));
        }

        foreach (var item in report.Items)
        {
            item.Id ??= IdGenerator.GenerateId();
            item.PolicyFlags ??= [];

            if (item.Amount < 0 || item.Quantity < 0)
            {
                context.Result.Fail(new ValidationResult(S["An expense can't be negative."], [nameof(ExpenseReport.Items)]));
            }
        }

        ExpenseCalculator.SetPeriod(report);

        return Task.CompletedTask;
    }
}
