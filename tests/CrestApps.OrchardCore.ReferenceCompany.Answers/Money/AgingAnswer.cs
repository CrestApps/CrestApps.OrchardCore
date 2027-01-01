namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// What an account owes in a currency, by how late it is.
/// </summary>
/// <param name="Account">The account's key.</param>
/// <param name="Currency">The currency.</param>
/// <param name="NotDue">What is not late.</param>
/// <param name="Days30">What is 1 to 30 days late.</param>
/// <param name="Days60">What is 31 to 60 days late.</param>
/// <param name="Days90">What is 61 to 90 days late.</param>
/// <param name="Older">What is later than that.</param>
/// <param name="Invoices">How many invoices owe it.</param>
public sealed record AgingAnswer(
    string Account,
    string Currency,
    decimal NotDue,
    decimal Days30,
    decimal Days60,
    decimal Days90,
    decimal Older,
    int Invoices)
{
    /// <summary>
    /// Gets what the account owes.
    /// </summary>
    public decimal Total => NotDue + Days30 + Days60 + Days90 + Older;
}
