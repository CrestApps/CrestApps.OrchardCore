namespace CrestApps.OrchardCore.Checkout.BankDebits.ViewModels;

/// <summary>
/// A bank account a payer can choose, or why they can't choose it now.
/// </summary>
/// <param name="MethodId">The ID of the saved payment method.</param>
/// <param name="Name">The name of the account and its last digits.</param>
/// <param name="Problem">Why it can't pay now, or <see langword="null"/>.</param>
/// <param name="AuthorizeUrl">Where the payer allows the payment, when that is what is missing.</param>
public sealed record BankPaymentOption(string MethodId, string Name, string Problem, string AuthorizeUrl);
