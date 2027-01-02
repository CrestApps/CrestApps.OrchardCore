using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Reference;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// A contact about which the gate and the reference don't agree.
/// </summary>
/// <param name="Index">Which of the run.</param>
/// <param name="Contact">The contact.</param>
/// <param name="Settings">What the company asks for itself.</param>
/// <param name="Decision">What the gate says.</param>
/// <param name="Answer">What the reference says.</param>
internal sealed record RuleDifference(int Index, PlannedContact Contact, OwnSettings Settings, OutboundDecision Decision, LawAnswer Answer)
{
    /// <summary>
    /// Gets a value indicating whether the gate lets something through that isn't lawful: the kind that must never happen.
    /// </summary>
    public bool IsUnlawful => !Answer.IsLawful;

    /// <summary>
    /// Gets what the two disagree about, to count by.
    /// </summary>
    public string Subject => IsUnlawful
        ? $"allowed though {string.Join(", ", Answer.Problems)} in {string.Join("+", Contact.Places.Select(place => place.Code))}"
        : $"stopped by {string.Join(", ", Decision.Results.Where(result => result.Outcome != OutboundOutcome.Allowed).Select(result => $"{result.RuleId}:{result.ReasonCode}").Distinct())}";

    /// <inheritdoc/>
    public override string ToString()
        => $"#{Index} {Subject}{Environment.NewLine}    {Contact.AtUtc:u} {(Contact.IsText ? "text" : "call")} {Contact.Reason} {Contact.Way} about {Contact.Subject ?? "?"} in {string.Join(", ", Contact.Places)}" +
            $"{Environment.NewLine}    agreed: {string.Join("; ", Contact.Agreements)}" +
            $"{Environment.NewLine}    earlier: {string.Join("; ", Contact.Earlier)}" +
            $"{Environment.NewLine}    stop calls {Contact.SaidStopToCalls}, texts {Contact.SaidStopToTexts}; registry {Contact.Registry} {Contact.RegistryAgeDays} days; new owner {Contact.HasNewOwner}; asked {Contact.AskedToCallBackUtc:u}; {Settings}";
}
