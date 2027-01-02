using YesSql.Indexes;

namespace CrestApps.OrchardCore.Expenses.Core.Indexes;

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
