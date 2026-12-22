using CrestApps.OrchardCore.Banking.Services;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Core.Services;

/// <summary>
/// Checks routing numbers, whose last digit is a check digit the ACH writer does not look at.
/// </summary>
internal static class AchRoutingNumbers
{
    public static bool IsValid(IEnumerable<IBankRoutingValidator> validators, string routingNumber)
        => validators.FirstOrDefault(validator => string.Equals(validator.Country, BankingConstants.Countries.UnitedStates, StringComparison.OrdinalIgnoreCase)) is { } validator
            && validator.TryNormalizeRoutingNumber(routingNumber, out _);
}
