using CrestApps.OrchardCore.Ach.Models;

namespace CrestApps.OrchardCore.Ach.Services;

/// <summary>
/// Classifies return codes by the table of the ACH debit design: R01 and R09 are retried at most twice; R02, R03 and
/// R04 make the account unusable; R05, R07, R10, R11 and R29 revoke the authorization and need a review; any other code
/// is recorded for a person to look at. Each classification also says which return rates the code counts toward.
/// </summary>
public sealed class AchReturnClassifier : IAchReturnClassifier
{
    /// <summary>
    /// How many times an entry returned for insufficient or uncollected funds may be presented again.
    /// </summary>
    public const int MaxRepresentments = 2;

    /// <inheritdoc />
    public AchReturnClassification Classify(string returnCode)
    {
        var code = returnCode?.Trim().ToUpperInvariant();
        var action = code switch
        {
            "R01" or "R09" => AchReturnAction.Retry,
            "R02" or "R03" or "R04" => AchReturnAction.AccountUnusable,
            "R05" or "R07" or "R10" or "R11" or "R29" => AchReturnAction.AuthorizationRevoked,
            _ => AchReturnAction.Other,
        };

        return new AchReturnClassification
        {
            ReturnCode = code,
            IsKnown = AchReturnCodes.IsKnown(code),
            Action = action,
            RequiresReview = action is AchReturnAction.AuthorizationRevoked or AchReturnAction.Other,
            MaxRepresentments = action == AchReturnAction.Retry ? MaxRepresentments : 0,
            Kind = AchReturnCodes.Contested.Contains(code, StringComparer.Ordinal)
                ? AchReturnKind.Contested
                : AchReturnCodes.Dishonored.Contains(code, StringComparer.Ordinal)
                    ? AchReturnKind.Dishonored
                    : AchReturnKind.Return,
            IsUnauthorized = AchReturnCodes.Unauthorized.Contains(code, StringComparer.Ordinal),
            IsAdministrative = AchReturnCodes.Administrative.Contains(code, StringComparer.Ordinal),
        };
    }
}
