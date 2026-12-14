using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Expenses.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Expenses.Core.Indexes;

/// <summary>
/// Indexes an expense report by number, person, status and days (plan M14 K).
/// </summary>
public sealed class ExpenseReportIndex : CatalogItemIndex
{
    public string Number { get; set; }

    public string UserId { get; set; }

    public string UserName { get; set; }

    public string StaffMemberId { get; set; }

    public string Status { get; set; }

    public string Currency { get; set; }

    public decimal Total { get; set; }

    public bool HasPolicyExceptions { get; set; }

    public DateTime? SubmittedUtc { get; set; }

    public DateTime? DecidedUtc { get; set; }

    public DateTime CreatedUtc { get; set; }
}

/// <summary>
/// Indexes each item of an expense report (plan M14 K): one row per item, by subject, customer, agreement, project,
/// category, day, whether it is billed on, and the report's status.
/// </summary>
public sealed class ExpenseItemIndex : MapIndex
{
    public string ReportId { get; set; }

    public string ItemId { get; set; }

    public string UserId { get; set; }

    public string Status { get; set; }

    public string SubjectKind { get; set; }

    public string SubjectId { get; set; }

    public string AccountId { get; set; }

    public string AgreementId { get; set; }

    public string ProjectId { get; set; }

    public string CategoryId { get; set; }

    public string PaymentMethod { get; set; }

    public bool Billable { get; set; }

    public bool Billed { get; set; }

    public decimal Amount { get; set; }

    public string Currency { get; set; }

    public decimal ConvertedAmount { get; set; }

    public string Merchant { get; set; }

    public DateTime Date { get; set; }
}

/// <summary>
/// Indexes an expense category by name.
/// </summary>
public sealed class ExpenseCategoryIndex : CatalogItemIndex, INameAwareIndex
{
    public string Name { get; set; }

    public bool Enabled { get; set; }
}

/// <summary>
/// Indexes an expense policy by name and category.
/// </summary>
public sealed class ExpensePolicyIndex : CatalogItemIndex, INameAwareIndex
{
    public string Name { get; set; }

    public string CategoryId { get; set; }

    public bool Enabled { get; set; }
}

/// <summary>
/// Indexes a mileage rate by name and first day.
/// </summary>
public sealed class MileageRateIndex : CatalogItemIndex, INameAwareIndex
{
    public string Name { get; set; }

    public DateTime EffectiveFrom { get; set; }

    public string Currency { get; set; }
}

/// <summary>
/// The lengths of the expense index columns.
/// </summary>
public static class ExpenseIndexing
{
    /// <summary>The length of an id.</summary>
    public const int IdLength = 26;

    /// <summary>The length of a kind, a status or a short value.</summary>
    public const int ShortLength = 64;

    /// <summary>The length of an id of another module's record.</summary>
    public const int ForeignIdLength = 64;

    /// <summary>The length of a name.</summary>
    public const int TextLength = 255;

    /// <summary>
    /// Shortens a value to a column's length.
    /// </summary>
    /// <param name="value">The value.</param>
    /// <param name="length">The column's length.</param>
    /// <returns>The value, at most that long.</returns>
    public static string Cut(string value, int length)
        => string.IsNullOrEmpty(value) || value.Length <= length ? value : value[..length];
}

/// <summary>
/// Maps <see cref="ExpenseReport"/> to <see cref="ExpenseReportIndex"/>.
/// </summary>
public sealed class ExpenseReportIndexProvider : IndexProvider<ExpenseReport>
{
    public ExpenseReportIndexProvider()
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ExpenseReport> context)
        => context.For<ExpenseReportIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(report => new ExpenseReportIndex
            {
                ItemId = report.ItemId,
                Number = ExpenseIndexing.Cut(report.Number, ExpenseIndexing.ShortLength),
                UserId = ExpenseIndexing.Cut(report.UserId, ExpenseIndexing.ForeignIdLength),
                UserName = ExpenseIndexing.Cut(report.UserName, ExpenseIndexing.TextLength),
                StaffMemberId = ExpenseIndexing.Cut(report.StaffMemberId, ExpenseIndexing.ForeignIdLength),
                Status = report.Status.ToString(),
                Currency = report.Currency,
                Total = report.Total,
                HasPolicyExceptions = report.HasPolicyExceptions,
                SubmittedUtc = report.SubmittedUtc,
                DecidedUtc = report.DecidedUtc,
                CreatedUtc = report.CreatedUtc,
            });
}

/// <summary>
/// Maps each item of an <see cref="ExpenseReport"/> to an <see cref="ExpenseItemIndex"/> row.
/// </summary>
public sealed class ExpenseItemIndexProvider : IndexProvider<ExpenseReport>
{
    public ExpenseItemIndexProvider()
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ExpenseReport> context)
        => context.For<ExpenseItemIndex>()
            .ExclusiveToDocumentType()
            .Map(report => (report.Items ?? []).Select(item => new ExpenseItemIndex
            {
                ReportId = report.ItemId,
                ItemId = ExpenseIndexing.Cut(item.Id, ExpenseIndexing.IdLength),
                UserId = ExpenseIndexing.Cut(report.UserId, ExpenseIndexing.ForeignIdLength),
                Status = report.Status.ToString(),
                SubjectKind = item.Subject.IsEmpty ? null : ExpenseIndexing.Cut(item.Subject.Kind, ExpenseIndexing.ShortLength),
                SubjectId = item.Subject.IsEmpty ? null : ExpenseIndexing.Cut(item.Subject.Id, ExpenseIndexing.ForeignIdLength),
                AccountId = ExpenseIndexing.Cut(item.AccountId, ExpenseIndexing.ForeignIdLength),
                AgreementId = ExpenseIndexing.Cut(item.AgreementId, ExpenseIndexing.ForeignIdLength),
                ProjectId = ExpenseIndexing.Cut(item.ProjectId, ExpenseIndexing.ForeignIdLength),
                CategoryId = ExpenseIndexing.Cut(item.CategoryId, ExpenseIndexing.ForeignIdLength),
                PaymentMethod = item.PaymentMethod.ToString(),
                Billable = item.Billable,
                Billed = !string.IsNullOrEmpty(item.BillableItemId),
                Amount = item.Amount,
                Currency = item.Currency,
                ConvertedAmount = item.ConvertedAmount,
                Merchant = ExpenseIndexing.Cut(item.Merchant?.Trim().ToUpperInvariant(), ExpenseIndexing.TextLength),
                Date = item.Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            }));
}

/// <summary>
/// Maps <see cref="ExpenseCategory"/> to <see cref="ExpenseCategoryIndex"/>.
/// </summary>
public sealed class ExpenseCategoryIndexProvider : IndexProvider<ExpenseCategory>
{
    public ExpenseCategoryIndexProvider()
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ExpenseCategory> context)
        => context.For<ExpenseCategoryIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(category => new ExpenseCategoryIndex
            {
                ItemId = category.ItemId,
                Name = ExpenseIndexing.Cut(category.Name, ExpenseIndexing.TextLength),
                Enabled = category.Enabled,
            });
}

/// <summary>
/// Maps <see cref="ExpensePolicy"/> to <see cref="ExpensePolicyIndex"/>.
/// </summary>
public sealed class ExpensePolicyIndexProvider : IndexProvider<ExpensePolicy>
{
    public ExpensePolicyIndexProvider()
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ExpensePolicy> context)
        => context.For<ExpensePolicyIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(policy => new ExpensePolicyIndex
            {
                ItemId = policy.ItemId,
                Name = ExpenseIndexing.Cut(policy.Name, ExpenseIndexing.TextLength),
                CategoryId = ExpenseIndexing.Cut(policy.CategoryId, ExpenseIndexing.ForeignIdLength),
                Enabled = policy.Enabled,
            });
}

/// <summary>
/// Maps <see cref="MileageRate"/> to <see cref="MileageRateIndex"/>.
/// </summary>
public sealed class MileageRateIndexProvider : IndexProvider<MileageRate>
{
    public MileageRateIndexProvider()
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<MileageRate> context)
        => context.For<MileageRateIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(rate => new MileageRateIndex
            {
                ItemId = rate.ItemId,
                Name = ExpenseIndexing.Cut(rate.Name, ExpenseIndexing.TextLength),
                EffectiveFrom = rate.EffectiveFrom.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                Currency = rate.Currency,
            });
}
