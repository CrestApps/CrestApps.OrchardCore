namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The company as an employer. Its tax number and its bank account are made up.
/// </summary>
/// <param name="Name">Its name.</param>
/// <param name="LegalName">Its legal name.</param>
/// <param name="TaxId">Its tax number.</param>
/// <param name="Street">The street of its address.</param>
/// <param name="City">The city.</param>
/// <param name="Region">The state.</param>
/// <param name="PostalCode">The postal code.</param>
/// <param name="BankAccount">The account pay comes from.</param>
/// <param name="RoutingNumber">The routing number of every bank account in the tables.</param>
public sealed record PeopleEmployer(
    string Name,
    string LegalName,
    string TaxId,
    string Street,
    string City,
    string Region,
    string PostalCode,
    string BankAccount,
    string RoutingNumber);
