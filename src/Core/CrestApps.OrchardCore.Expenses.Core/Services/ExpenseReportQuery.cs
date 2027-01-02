using CrestApps.OrchardCore.Expenses.Models;

namespace CrestApps.OrchardCore.Expenses.Core.Services;

/// <summary>
/// Filters a list of expense reports.
/// </summary>
public sealed class ExpenseReportQuery
{
    /// <summary>Gets or sets the text the number, title or person contains.</summary>
    public string Search { get; set; }

    /// <summary>Gets or sets the status, or <see langword="null"/> for all.</summary>
    public ExpenseReportStatus? Status { get; set; }

    /// <summary>Gets or sets the person, or <see langword="null"/> for everyone the scope allows.</summary>
    public string UserId { get; set; }

    /// <summary>Gets or sets whether only reports with an item outside policy are listed.</summary>
    public bool PolicyExceptionsOnly { get; set; }

    /// <summary>Gets or sets how many to skip.</summary>
    public int Skip { get; set; }

    /// <summary>Gets or sets how many to return.</summary>
    public int Take { get; set; } = 20;
}
