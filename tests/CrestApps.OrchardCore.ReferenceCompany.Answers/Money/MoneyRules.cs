namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// The company's rules for billing and chasing, from <c>money.json</c>.
/// </summary>
/// <param name="ApprovalThreshold">The total from which an invoice needs a second person.</param>
/// <param name="ChaseAfterDaysLate">How many days late an invoice is before the company asks for it.</param>
/// <param name="BilledThrough">The last day recurring plans and agreements were billed by themselves. What came due later is still to be billed.</param>
/// <param name="AgreementTerm">The key of the payment term of an agreement's invoices.</param>
public sealed record MoneyRules(
    decimal ApprovalThreshold,
    int ChaseAfterDaysLate,
    DateOnly BilledThrough,
    string AgreementTerm);
