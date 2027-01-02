using System.Globalization;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.DncRegistry;
using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Rules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Rules;

/// <summary>
/// Keeps marketing away from numbers on a national do-not-call registry, and every unasked contact away from numbers on
/// the site's own lists. A consent can lift the first, as the registry's rule says, and never the second.
/// </summary>
public sealed class DoNotCallListRule : IOutboundRule
{
    // The person asked for these, or they aren't a contact with the person at all.
    private static readonly string[] _askedFor =
    [
        ConsentPurposes.SecurityCode,
        ConsentPurposes.ComplianceReply,
        ConsentPurposes.ServiceTransfer,
        ConsentPurposes.RequestedCallback,
        ConsentPurposes.ConversationReply,
    ];

    /// <inheritdoc/>
    public string Name => "do-not-call-list";

    /// <inheritdoc/>
    public string Family => OutboundRuleFamilies.Registry;

    /// <inheritdoc/>
    public IReadOnlyCollection<string> FactKeys { get; } =
    [
        OutboundFactKeys.DoNotCall,
        OutboundFactKeys.ConsentGrants,
    ];

    /// <inheritdoc/>
    public IEnumerable<OutboundRuleResult> Evaluate(OutboundRuleContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var fact = context.Facts.Get(OutboundFactKeys.DoNotCall);

        if (fact.State != OutboundFactState.Known)
        {
            yield return this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, fact.Problem);

            yield break;
        }

        var lists = fact.As<DoNotCallFact>().Lists;

        yield return JudgeOwnLists(context, lists);

        foreach (var applicable in context.GetRules(OutboundRuleFamilies.Registry))
        {
            yield return JudgeRegistry(context, lists, applicable.Version.GetParameters<RegistryParameters>()).For(applicable);
        }
    }

    private OutboundRuleResult JudgeOwnLists(OutboundRuleContext context, DoNotCallListAnswer[] lists)
    {
        var isText = string.Equals(context.Request.Channel, ConsentChannels.Sms, StringComparison.OrdinalIgnoreCase);

        // A list of numbers not to call says nothing about a text with news of an order.
        if (_askedFor.Contains(context.Request.Purpose, StringComparer.OrdinalIgnoreCase) || (isText && !context.IsMarketing))
        {
            return this.Pass(OutboundReasonCodes.NotApplicable);
        }

        var own = lists.Where(list => !list.IsNational).ToArray();
        var listed = own.FirstOrDefault(list => list.State == DoNotCallListState.Listed);

        if (listed is not null)
        {
            return this.Refuse(OutboundReasonCodes.OnOwnList, listed.Name);
        }

        var silent = own.FirstOrDefault(list => list.State == DoNotCallListState.CouldNotCheck);

        return silent is null
            ? this.Pass()
            : this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, silent.Name);
    }

    private OutboundRuleResult JudgeRegistry(OutboundRuleContext context, DoNotCallListAnswer[] lists, RegistryParameters parameters)
    {
        var numberCountry = context.Location?.NumberCountry;

        if (!string.IsNullOrEmpty(numberCountry) && !string.Equals(numberCountry, parameters.Registry, StringComparison.OrdinalIgnoreCase))
        {
            return this.Pass("number-of-another-country");
        }

        var answers = lists
            .Where(list => string.Equals(list.Country, parameters.Registry, StringComparison.OrdinalIgnoreCase))
            .ToArray();

        // Somebody who agreed may be called whatever the registry says, also when it can't be asked.
        var waiver = ConsentMatcher.FindWaiver(
            parameters.WaivedBy,
            context.Facts.Get(OutboundFactKeys.ConsentGrants).As<ConsentGrantsFact>()?.Grants,
            context.Request,
            context.NowUtc);

        if (waiver is not null)
        {
            return this.Pass($"consent:{waiver.GrantId}");
        }

        var listed = answers.FirstOrDefault(answer => answer.State == DoNotCallListState.Listed);

        if (listed is not null)
        {
            return this.Refuse(OutboundReasonCodes.OnNationalRegistry, listed.Name);
        }

        var days = GetMaximumDays(context, parameters);

        // A site may have two ways to ask; one good answer is enough.
        if (answers.Any(answer => answer.State == DoNotCallListState.NotListed && GetAge(context, answer) <= days))
        {
            return this.Pass();
        }

        var silent = answers.FirstOrDefault(answer => answer.State == DoNotCallListState.CouldNotCheck);

        if (silent is not null)
        {
            return this.Wait(context.RetryUtc, OutboundReasonCodes.EvidenceUnavailable, silent.Name);
        }

        var old = answers.FirstOrDefault(answer => answer.State == DoNotCallListState.NotListed);

        if (old is not null)
        {
            return this.Refuse(OutboundReasonCodes.RegistryCopyTooOld, GetAge(context, old).ToString(CultureInfo.InvariantCulture));
        }

        if (answers.Any(answer => answer.State == DoNotCallListState.NotCovered))
        {
            return this.Refuse(OutboundReasonCodes.RegistryNotCovered, parameters.Registry);
        }

        // Nobody has asked the registry. A person who dials by hand is told and decides; a machine doesn't dial.
        return context.IsAutomated
            ? this.Refuse(OutboundReasonCodes.RegistryNotSetUp, parameters.Registry)
            : this.Pass(OutboundReasonCodes.RegistryNotSetUp);
    }

    private static int GetMaximumDays(OutboundRuleContext context, RegistryParameters parameters)
        => context.Site.RegistryCopyDays is { } days
            ? Math.Min(days, parameters.MaximumCopyDays)
            : parameters.MaximumCopyDays;

    private static int GetAge(OutboundRuleContext context, DoNotCallListAnswer answer)
        => answer.AsOfUtc is null
            ? 0
            : DateOnly.FromDateTime(context.NowUtc).DayNumber - DateOnly.FromDateTime(answer.AsOfUtc.Value).DayNumber;
}
