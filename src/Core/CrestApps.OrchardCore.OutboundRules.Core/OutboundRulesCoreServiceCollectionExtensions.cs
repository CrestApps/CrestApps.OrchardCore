using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Core.Facts;
using CrestApps.OrchardCore.OutboundRules.Core.Rules;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Core.Texts;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.Parties;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Localization;
using OrchardCore.Notifications;
using OrchardCore.Sms;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers the gate.
/// </summary>
public static class OutboundRulesCoreServiceCollectionExtensions
{
    private const string SmsNotificationMethod = "SMS";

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
        services.TryAddScoped<OutboundRuleConfirmationStore>();
        services.TryAddScoped<OutboundRuleCatalog>();
        services.TryAddScoped<CallingScheduleChoices>();
        services.TryAddScoped<OutboundRuleReviews>();
        services.TryAddScoped<OutboundRuleNames>();
        services.TryAddScoped<OutboundRuleTexts>();
        services.TryAddScoped<OutboundFactTexts>();
        services.TryAddScoped<OutboundNumberCheck>();
        services.TryAddSingleton<OutboundRuleSetArchive>();
        services.TryAddScoped<IOutboundDecisionStore, OutboundDecisionStore>();
        services.TryAddScoped<IOutboundRulesGate, DefaultOutboundRulesGate>();

        // A carrier's client needs the gate for a leg it rings again, and the gate may ask that same client for a fact, such as
        // which numbers the account owns. Resolved when it is used, neither waits for the other to be built.
        services.TryAddScoped(provider => new Lazy<IOutboundRulesGate>(provider.GetRequiredService<IOutboundRulesGate>));
        services.TryAddScoped<IOutboundLegGuard, OutboundLegGuard>();
        services.TryAddScoped<OutboundAttemptReporter>();
        services.TryAddScoped<IOutboundAttemptReporter>(provider => provider.GetRequiredService<OutboundAttemptReporter>());
        services.TryAddScoped<IOutboundObligationReporter>(provider => provider.GetRequiredService<OutboundAttemptReporter>());
        services.TryAddScoped<OutboundOverrides>();
        services.TryAddScoped<OutboundLegs>();
        services.TryAddScoped<OutboundTransfers>();
        services.TryAddScoped<OutboundTexts>();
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
        services.TryAddScoped<OutboundPurposeClaims>();
        services.TryAddScoped<OutboundPreviews>();
        services.AddResumableStep<OutboundPreviewStep>();
        services.TryAddScoped<OutboundReplayer>();
        services.TryAddScoped<OutboundAudits>();
        services.AddResumableStep<OutboundAuditStep>();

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
            .AddOutboundFactSource<OwnHoursFactSource>()
            .AddOutboundSource(OutboundNumberCheck.CallSourceKey, source =>
            {
                source.DisplayName = LocalizationSource.Create<OutboundNumberCheck>("Check of a call");
                source.Technology = OutboundTechnology.HumanDialed;
            })
            .AddOutboundSource(OutboundNumberCheck.TextSourceKey, source =>
            {
                source.DisplayName = LocalizationSource.Create<OutboundNumberCheck>("Check of a text");
                source.Channel = ConsentChannels.Sms;
                source.Technology = OutboundTechnology.HumanDialed;
            });
    }

    /// <summary>
    /// Puts the gate in front of every SMS provider, and tells it what Orchard Core's own texts are for. Call it from a
    /// startup that runs after the one that registers the SMS service (<see cref="ServiceDecorators.Order"/>).
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddOutboundSmsGuard(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        ServiceDecorators.Decorate<ISmsProviderResolver>(services, (serviceProvider, inner) =>
            ActivatorUtilities.CreateInstance<GuardedSmsProviderResolver>(serviceProvider, inner));

        return services
            .AddOutboundSource(OrchardTextSources.Service, source =>
            {
                source.DisplayName = LocalizationSource.Create("Text by another module", typeof(OrchardTextSources));
                source.Channel = ConsentChannels.Sms;
            })
            .AddOutboundSource(OrchardTextSources.SignIn, source =>
            {
                source.DisplayName = LocalizationSource.Create("Sign-in code", typeof(OrchardTextSources));
                source.Channel = ConsentChannels.Sms;
                source.DefaultPurpose = ConsentPurposes.SecurityCode;
                source.PermittedPurposes.Add(ConsentPurposes.SecurityCode);
            })
            .AddOutboundSource(OrchardTextSources.Notification, source =>
            {
                source.DisplayName = LocalizationSource.Create("Notification by text", typeof(OrchardTextSources));
                source.Channel = ConsentChannels.Sms;
                source.DefaultPurpose = ConsentPurposes.Transactional;
                source.PermittedPurposes.Add(ConsentPurposes.Transactional);
            })
            .AddOutboundSource(OrchardTextSources.Test, source =>
            {
                source.DisplayName = LocalizationSource.Create("Test text", typeof(OrchardTextSources));
                source.Channel = ConsentChannels.Sms;
                source.Technology = OutboundTechnology.HumanDialed;
                source.DefaultPurpose = ConsentPurposes.Transactional;
                source.PermittedPurposes.Add(ConsentPurposes.Transactional);
            });
    }

    /// <summary>
    /// Says what Orchard Core's notifications by text are for.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddOutboundSmsNotificationPurpose(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        ServiceDecorators.Decorate<INotificationMethodProvider>(services, (_, inner) =>
            string.Equals(inner.Method, SmsNotificationMethod, StringComparison.OrdinalIgnoreCase)
                ? new PurposeNotificationMethodProvider(inner)
                : inner);

        return services;
    }
}
