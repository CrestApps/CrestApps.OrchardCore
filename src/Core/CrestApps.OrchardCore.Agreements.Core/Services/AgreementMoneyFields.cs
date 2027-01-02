using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// The fields of an agreement that hold money, kept in one place for every writer of an agreement as JSON: someone without
/// <see cref="AgreementsPermissions.ViewAgreementFinancials"/> gets it without them. The amount of a money entitlement
/// stays, as it is what the agreement gives, and so do the terms other modules keep in its properties.
/// </summary>
public static class AgreementMoneyFields
{
    /// <summary>
    /// Takes the money out of an agreement written as JSON: the recurring lines, the milestones' amounts, the overage
    /// rates and the prices of the automatic top-ups.
    /// </summary>
    /// <param name="agreement">The agreement as JSON, which is changed.</param>
    /// <param name="naming">How the JSON names the properties; <see langword="null"/> when as the classes do.</param>
    public static void Remove(JsonObject agreement, JsonNamingPolicy naming = null)
    {
        ArgumentNullException.ThrowIfNull(agreement);

        agreement.Remove(Name(nameof(Agreement.Additions)));

        foreach (var milestone in ObjectsOf(agreement, nameof(Agreement.Milestones)))
        {
            milestone.Remove(Name(nameof(AgreementMilestone.Amount)));
        }

        foreach (var entitlement in ObjectsOf(agreement, nameof(Agreement.Entitlements)))
        {
            entitlement.Remove(Name(nameof(AgreementEntitlement.OverageRate)));
            (entitlement[Name(nameof(AgreementEntitlement.TopUp))] as JsonObject)?.Remove(Name(nameof(EntitlementTopUp.Price)));
        }

        foreach (var period in ObjectsOf(agreement, nameof(Agreement.ClosedPeriods)))
        {
            period.Remove(Name(nameof(AgreementClosedPeriod.OverageRate)));
        }

        foreach (var adjustment in ObjectsOf(agreement, nameof(Agreement.LateAdjustments)))
        {
            adjustment.Remove(Name(nameof(AgreementLateAdjustment.OverageRate)));
        }

        string Name(string property) => naming?.ConvertName(property) ?? property;

        IEnumerable<JsonObject> ObjectsOf(JsonObject item, string property)
            => (item[Name(property)] as JsonArray ?? []).OfType<JsonObject>();
    }
}
