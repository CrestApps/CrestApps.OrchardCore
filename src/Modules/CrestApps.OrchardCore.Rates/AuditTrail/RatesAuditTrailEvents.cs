using Microsoft.Extensions.Options;
using OrchardCore.AuditTrail.Services.Models;

namespace CrestApps.OrchardCore.Rates.AuditTrail;

/// <summary>
/// The Audit Trail events of Rates: every change to a work role or a rate card.
/// </summary>
internal sealed class RatesAuditTrailEvents : IConfigureOptions<AuditTrailOptions>
{
    public const string CategoryName = "Rates";
    public const string WorkRoleCreated = "WorkRoleCreated";
    public const string WorkRoleUpdated = "WorkRoleUpdated";
    public const string WorkRoleDeleted = "WorkRoleDeleted";

    /// <summary>
    /// A rate card was added.
    /// </summary>
    public const string RateCardCreated = "RateCardCreated";

    /// <summary>
    /// A rate card was changed, activated or retired.
    /// </summary>
    public const string RateCardUpdated = "RateCardUpdated";

    /// <summary>
    /// A rate card was removed.
    /// </summary>
    public const string RateCardDeleted = "RateCardDeleted";

    public void Configure(AuditTrailOptions options)
    {
        options.For<RatesAuditTrailEvents>(CategoryName, S => S["Rates"])
            .WithEvent(WorkRoleCreated, S => S["Work role added"], S => S["Someone added a work role."], enableByDefault: true)
            .WithEvent(WorkRoleUpdated, S => S["Work role changed"], S => S["Someone changed a work role."], enableByDefault: true)
            .WithEvent(WorkRoleDeleted, S => S["Work role removed"], S => S["Someone removed a work role."], enableByDefault: true)
            .WithEvent(RateCardCreated, S => S["Rate card added"], S => S["Someone added a rate card."], enableByDefault: true)
            .WithEvent(RateCardUpdated, S => S["Rate card changed"], S => S["Someone changed, activated or retired a rate card."], enableByDefault: true)
            .WithEvent(RateCardDeleted, S => S["Rate card removed"], S => S["Someone removed a rate card."], enableByDefault: true);
    }
}
