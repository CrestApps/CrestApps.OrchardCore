using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.SiteSettings;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Steps;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Recipes;

// Each schema is registered under the same feature that registers the recipe step it describes, so a tenant never
// advertises a step it cannot run, and never runs a step that no schema describes.

/// <summary>
/// Registers recipe step schemas for the Contact Center base feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.ContactCenter")]
public sealed class ContactCenterRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, ContactCenterVoiceMediaRecipeStep>();
        services.AddRecordsDeploymentStepSchema("ContactCenterVoiceMediaDeploymentStep", "Contact center voice media library", "Exports the voice media.");
        services.AddScoped<ISiteSettingsSchemaDefinition, ContactCenterExternalTransferSettingsSchema>();
    }
}

/// <summary>
/// Registers site settings schemas for the Contact Center call recording feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.ContactCenter.Recording")]
public sealed class ContactCenterRecordingRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ISiteSettingsSchemaDefinition, ContactCenterRecordingSettingsSchema>();
    }
}

/// <summary>
/// Registers site settings schemas for the Contact Center secure capture feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.ContactCenter.SecureCapture")]
public sealed class ContactCenterSecureCaptureRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ISiteSettingsSchemaDefinition, SecureCaptureSettingsSchema>();
    }
}

/// <summary>
/// Registers recipe step schemas for the Contact Center queues feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.ContactCenter.Queues")]
public sealed class ContactCenterQueuesRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, ContactCenterSkillRecipeStep>();
        services.AddScoped<IRecipeStep, ContactCenterQueueGroupRecipeStep>();
        services.AddScoped<IRecipeStep, ContactCenterQueueRecipeStep>();
        services.AddRecordsDeploymentStepSchema("ContactCenterQueueDeploymentStep", "Contact center queues", "Exports the contact center queues.");
        services.AddRecordsDeploymentStepSchema("ContactCenterQueueGroupDeploymentStep", "Contact center queue groups", "Exports the contact center queue groups.");
        services.AddRecordsDeploymentStepSchema("ContactCenterSkillDeploymentStep", "Contact center skills", "Exports the skills of the contact center.");
    }
}

/// <summary>
/// Registers recipe step schemas for the Contact Center business hours feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.ContactCenter.BusinessHours")]
public sealed class ContactCenterBusinessHoursRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, ContactCenterBusinessHoursCalendarRecipeStep>();
    }
}

/// <summary>
/// Registers recipe step schemas for the Contact Center agent entitlements feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.ContactCenter.AgentEntitlements")]
public sealed class ContactCenterAgentEntitlementsRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, ContactCenterAgentEntitlementRecipeStep>();
        services.AddRecordsDeploymentStepSchema("ContactCenterAgentEntitlementDeploymentStep", "Contact center agent entitlements", "Exports the agent entitlements.");
    }
}

/// <summary>
/// Registers recipe step schemas for the Contact Center agents feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.ContactCenter.Agents")]
public sealed class ContactCenterAgentsRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, AgentStateReasonCodeRecipeStep>();
        services.AddRecordsDeploymentStepSchema("AgentStateReasonCodeDeploymentStep", "Agent state reason codes", "Exports the agent state reason codes.");
    }
}

/// <summary>
/// Registers recipe step schemas for the Contact Center inbound voice feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.ContactCenter.InboundVoice")]
public sealed class ContactCenterInboundVoiceRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, ContactCenterEntryPointRecipeStep>();
        services.AddRecordsDeploymentStepSchema("ContactCenterEntryPointDeploymentStep", "Contact center entry points", "Exports the contact center entry points.");
    }
}

/// <summary>
/// Registers recipe step schemas for the Contact Center dialer feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.ContactCenter.Dialer")]
public sealed class ContactCenterDialerRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, ContactCenterDialerProfileRecipeStep>();
        services.AddRecordsDeploymentStepSchema("ContactCenterDialerProfileDeploymentStep", "Contact center dialer profiles", "Exports the dialer profiles.");
    }
}

/// <summary>
/// Registers recipe step schemas for the Omnichannel activities feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.Omnichannel.Activities")]
public sealed class OmnichannelActivitiesRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, OmnichannelCampaignGroupRecipeStep>();
        services.AddScoped<IRecipeStep, OmnichannelCampaignRecipeStep>();
        services.AddScoped<IRecipeStep, OmnichannelChannelEndpointRecipeStep>();
        services.AddScoped<IRecipeStep, OmnichannelDispositionRecipeStep>();
        services.AddScoped<IRecipeStep, OmnichannelCadenceRecipeStep>();
        services.AddScoped<IRecipeStep, OmnichannelSubjectActionRecipeStep>();
        services.AddRecordsDeploymentStepSchema("CadenceDeploymentStep", "Omnichannel cadences", "Exports the cadences.");
        services.AddRecordsDeploymentStepSchema("OmnichannelCampaignDeploymentStep", "Omnichannel campaigns", "Exports the campaigns.");
        services.AddRecordsDeploymentStepSchema("OmnichannelCampaignGroupDeploymentStep", "Omnichannel campaign groups", "Exports the campaign groups.");
        services.AddRecordsDeploymentStepSchema("OmnichannelChannelEndpointDeploymentStep", "Omnichannel addresses", "Exports the channel endpoints.");
        services.AddRecordsDeploymentStepSchema("OmnichannelDispositionDeploymentStep", "Omnichannel dispositions", "Exports the dispositions.");
        services.AddRecordsDeploymentStepSchema("OmnichannelSubjectActionDeploymentStep", "Omnichannel subject actions", "Exports the subject actions.");
    }
}

/// <summary>
/// Registers recipe step schemas for the Omnichannel CRM feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.Omnichannel.Crm")]
public sealed class OmnichannelCrmRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, OmnichannelLeadStatusRecipeStep>();
        services.AddScoped<IRecipeStep, OmnichannelOpportunityStageRecipeStep>();
        services.AddRecordsDeploymentStepSchema("LeadStatusDeploymentStep", "Omnichannel lead statuses", "Exports the lead statuses.");
        services.AddRecordsDeploymentStepSchema("OpportunityStageDeploymentStep", "Omnichannel opportunity stages", "Exports the opportunity stages.");
    }
}

/// <summary>
/// Registers recipe step schemas for the Omnichannel messaging workspace feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.Omnichannel.Messaging")]
public sealed class OmnichannelMessagingRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, OmnichannelMessageTemplateRecipeStep>();
        services.AddRecordsDeploymentStepSchema("OmnichannelMessageTemplateDeploymentStep", "Messaging templates", "Exports the message templates.");
    }
}

/// <summary>
/// Registers recipe step and site settings schemas for the Telephony feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.Telephony")]
public sealed class TelephonyRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TelephonyExtensionRecipeStep>();
        services.AddRecordsDeploymentStepSchema("TelephonyExtensionDeploymentStep", "Telephony extensions", "Exports the telephony extensions.");
        services.AddScoped<ISiteSettingsSchemaDefinition, TelephonySettingsSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, TelephonyCostSettingsSchema>();
    }
}

/// <summary>
/// Registers site settings schemas for the soft phone widget feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.Telephony.SoftPhone")]
public sealed class TelephonySoftPhoneRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ISiteSettingsSchemaDefinition, SoftPhoneWidgetSettingsSchema>();
    }
}

/// <summary>
/// Registers recipe step and site settings schemas for the Telnyx provider feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.Telnyx")]
public sealed class TelnyxRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TelnyxSettingsRecipeStep>();
        services.AddRecordsDeploymentStepSchema("TelnyxSettingsDeploymentStep", "Telnyx settings", "Exports the Telnyx voice settings, without the secrets they hold.");
        services.AddScoped<ISiteSettingsSchemaDefinition, TelnyxSettingsSchema>();
    }
}

/// <summary>
/// Registers recipe step and site settings schemas for the Telnyx SMS feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.Telnyx.Sms")]
public sealed class TelnyxSmsRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, TelnyxSmsSettingsRecipeStep>();
        services.AddRecordsDeploymentStepSchema("TelnyxSmsSettingsDeploymentStep", "Telnyx SMS settings", "Exports the Telnyx SMS settings, without the secrets they hold.");
        services.AddScoped<ISiteSettingsSchemaDefinition, TelnyxSmsSettingsSchema>();
    }
}

/// <summary>
/// Registers recipe step and site settings schemas for the Asterisk provider feature.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.Asterisk")]
public sealed class AsteriskRecipeStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IRecipeStep, AsteriskSettingsRecipeStep>();
        services.AddRecordsDeploymentStepSchema("AsteriskSettingsDeploymentStep", "Asterisk settings", "Exports the Asterisk provider settings, without the secrets they hold.");
        services.AddScoped<ISiteSettingsSchemaDefinition, AsteriskSettingsSchema>();
    }
}
