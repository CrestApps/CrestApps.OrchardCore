using CrestApps.Core.Data.YesSql.Indexes;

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
