using Microsoft.AspNetCore.Mvc;

namespace CrestApps.OrchardCore.Customers.Services;

/// <summary>
/// What following a guest-order claim link did (see <see cref="GuestOrderClaims.ClaimAsync"/>).
/// </summary>
/// <param name="Result">What happened.</param>
/// <param name="LoginRefusal">For <see cref="GuestOrderClaimResult.LoginRefused"/>, the answer of the login policy that
/// refused the account, which the request returns as the other proof flows do; otherwise <see langword="null"/>.</param>
public sealed record GuestOrderClaimOutcome(GuestOrderClaimResult Result, IActionResult LoginRefusal = null);
