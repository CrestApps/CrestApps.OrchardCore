using CrestApps.OrchardCore.OutboundRules.Core.Facts;
using CrestApps.OrchardCore.OutboundRules.Core.Rules;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.Parties;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the gate.
/// </summary>
public static class OutboundRulesCoreServiceCollectionExtensions
{
    /// <summary>
    /// Adds the gate without a rule or a source of facts, which refuses everything. <see cref="AddOutboundRules"/> adds
    /// them.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddOutboundRulesGate(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IOutboundRuleSetProvider, EmbeddedOutboundRuleSetProvider>();
        services.TryAddSingleton<OutboundRuleEvaluator>();
        services.TryAddScoped<OutboundFactCollector>();
        services.TryAddScoped<OutboundRulesSettingsReader>();
        services.TryAddScoped<IOutboundDecisionStore, OutboundDecisionStore>();
        services.TryAddScoped<IOutboundRulesGate, DefaultOutboundRulesGate>();
        services.TryAddScoped<IOutboundLegGuard, OutboundLegGuard>();
        services.TryAddScoped<OutboundAttemptReporter>();
        services.TryAddScoped<IOutboundAttemptReporter>(provider => provider.GetRequiredService<OutboundAttemptReporter>());
        services.TryAddScoped<IOutboundObligationReporter>(provider => provider.GetRequiredService<OutboundAttemptReporter>());
        services.TryAddScoped<OutboundLegs>();
        services.TryAddScoped<OutboundTransfers>();
        services.TryAddScoped<IOutboundDecisionDescriber, OutboundDecisionDescriber>();

        return services;
    }

    /// <summary>
    /// Adds the gate with the platform's own rules and facts. The host registers the index provider and the migration of
    /// the decisions.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddOutboundRules(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddConsent();
        services.AddConsentTermSource<OutboundConsentTermSource>();
        services.AddPartyBillingProfiles();
        services.TryAddScoped<IReassignedNumberStore, ReassignedNumberStore>();

        return services
            .AddOutboundRulesGate()
            .AddOutboundRule<CoverageRule>()
            .AddOutboundRule<OptOutRule>()
            .AddOutboundRule<DoNotCallListRule>()
            .AddOutboundRule<CallingHoursRule>()
            .AddOutboundRule<ConsentRequiredRule>()
            .AddOutboundRule<ContactFrequencyRule>()
            .AddOutboundRule<VoiceDisclosureRule>()
            .AddOutboundRule<RecordingRule>()
            .AddOutboundRule<MessageContentRule>()
            .AddOutboundRule<CallerIdRule>()
            .AddOutboundRule<MessagingRegistrationRule>()
            .AddOutboundRule<ReassignedNumberRule>()
            .AddOutboundRule<RequestedCallbackRule>()
            .AddLocationEvidenceSource<NumberLocationEvidenceSource>()
            .AddLocationEvidenceSource<PartyAddressEvidenceSource>()
            .AddOutboundFactSource<SiteRulesFactSource>()
            .AddOutboundFactSource<LocationFactSource>()
            .AddOutboundFactSource<OptOutFactSource>()
            .AddOutboundFactSource<DoNotCallFactSource>()
            .AddOutboundFactSource<ConsentGrantsFactSource>()
            .AddOutboundFactSource<ReassignedNumberFactSource>()
            .AddOutboundFactSource<AttemptsFactSource>()
            .AddOutboundFactSource<CallerIdFactSource>()
            .AddOutboundFactSource<SenderRegistrationFactSource>()
            .AddOutboundFactSource<OwnHoursFactSource>();
    }
}
