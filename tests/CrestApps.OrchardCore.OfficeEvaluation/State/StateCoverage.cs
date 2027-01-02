namespace CrestApps.OrchardCore.OfficeEvaluation.State;

/// <summary>
/// Which stored documents the areas of the company's state already show.
/// </summary>
internal static class StateCoverage
{
    /// <summary>
    /// What the name of an area with documents as they are stored starts with.
    /// </summary>
    public const string DocumentsPrefix = "documents/";

    private static readonly Dictionary<string, string> _areas = new(StringComparer.Ordinal)
    {
        ["User"] = "users",
        ["Customer"] = "customers",
        ["StockItem"] = "stock",
        ["PurchaseOrder"] = "purchaseOrders",
        ["Order"] = "orders",
        ["OrderReturn"] = "orderReturns",
        ["GiftCard"] = "giftCards",
        ["Coupon"] = "coupons",
        ["Invoice"] = "invoices",
        ["CreditNote"] = "creditNotes",
        ["RecurringPlan"] = "recurringPlans",
        ["Agreement"] = "agreements",
        ["Transaction"] = "transactions",
        ["Timesheet"] = "timesheets",
        ["TimeOffRequest"] = "timeOff",
        ["EmployeePayProfile"] = "payProfiles",
        ["EmployeePayItem"] = "payItems",
        ["GarnishmentOrder"] = "garnishments",
        ["BankAccount"] = "bankAccounts",
        ["PayRun"] = "payRuns",
        ["SchedulingResource"] = "technicians",
        ["Appointment"] = "visits",
        ["OmnichannelActivity"] = "activities",
        ["ContentItem/Account"] = "accounts",
        ["ContentItem/Contact"] = "contacts",
        ["ContentItem/Lead"] = "leads",
        ["ContentItem/SalesOpportunity"] = "opportunities",
        ["ContentItem/Ticket"] = "tickets",
    };

    /// <summary>
    /// Gets the area that shows the documents of an area of documents, or <see langword="null"/> when none does.
    /// </summary>
    public static string GetArea(string documentsArea)
        => documentsArea.StartsWith(DocumentsPrefix, StringComparison.Ordinal) ? _areas.GetValueOrDefault(documentsArea.Substring(DocumentsPrefix.Length)) : null;
}
