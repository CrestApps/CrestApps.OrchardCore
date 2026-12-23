using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Recipes;

/// <summary>
/// Describes <see cref="OmnichannelSubjectPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class OmnichannelSubjectPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(OmnichannelSubjectPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => Record(
            "The settings of the part on a content type.",
            (nameof(OmnichannelSubjectPartSettings), Record(
                "How activities of the subject type run. The outbound channel, endpoint and campaign are chosen when an activity batch is loaded.",
                (nameof(OmnichannelSubjectPartSettings.Direction), Choice<SubjectDirection>("The primary communication direction for the subject. New subjects default to Outbound.")),
                (nameof(OmnichannelSubjectPartSettings.InteractionType), Choice<ActivityInteractionType>("The interaction type used for inbound activities of this subject. This value is only meaningful when Direction is Inbound; for outbound work the interaction type is derived when the activity batch is loaded.")),
                (nameof(OmnichannelSubjectPartSettings.Channel), Text("The communication channel used for inbound activities of this subject. This value is only meaningful when Direction is Inbound; for outbound work the channel is chosen when the activity batch is loaded.")),
                (nameof(OmnichannelSubjectPartSettings.ChannelEndpointId), Text("The channel endpoint used for inbound activities of this subject. This value is only meaningful when Direction is Inbound; for outbound work the endpoint is chosen when the activity batch is loaded.")),
                (nameof(OmnichannelSubjectPartSettings.DefaultCampaignId), Text("The optional default campaign for the subject. It is applied directly to manually created and inbound activities, and is used as the fallback when an activity batch does not choose a campaign. Campaigns are used for grouping and reporting only.")),
                (nameof(OmnichannelSubjectPartSettings.RequireDisposition), Flag("Whether a disposition must be selected before an activity using this subject can be completed. This is the single decision-control policy that applies to both inbound and outbound activities and is enforced by the activity disposition service. It is enabled by default because the disposition is what drives the subject flow actions; it should only be disabled for fire-and-forget notification subjects that have no outcome to record.")))),
            (nameof(OmnichannelSubjectAISettings), Record(
                "How automated (AI-driven) interactions of the subject behave, used when the AI feature is on.",
                (nameof(OmnichannelSubjectAISettings.ProfileId), Text("The AI profile identifier used for automated interactions of this subject. It is used as the pre-selected profile when an activity batch is loaded and may be overridden per batch.")),
                (nameof(OmnichannelSubjectAISettings.SubjectGoal), Text("A clear description of what success looks like for this automated subject. The AI uses it to determine when the interaction can be terminated.")),
                (nameof(OmnichannelSubjectAISettings.InitialOutboundPromptPattern), Text("The initial message used to start an automated conversation with the customer.")),
                (nameof(OmnichannelSubjectAISettings.SpeechToTextDeploymentName), Text("The optional speech-to-text deployment name used for automated phone calls. When empty, the site default speech-to-text deployment is used.")),
                (nameof(OmnichannelSubjectAISettings.TextToSpeechDeploymentName), Text("The optional text-to-speech deployment name used for automated phone calls. When empty, the site default text-to-speech deployment is used.")),
                (nameof(OmnichannelSubjectAISettings.TextToSpeechVoiceId), Text("The optional text-to-speech voice identifier used for automated phone calls. When empty, the site default voice is used.")),
                (nameof(OmnichannelSubjectAISettings.AllowAIToUpdateContact), Flag("Whether the AI is allowed to update the contact.")),
                (nameof(OmnichannelSubjectAISettings.AllowAIToUpdateSubject), Flag("Whether the AI is allowed to update the subject.")),
                (nameof(OmnichannelSubjectAISettings.NoResponseTimeoutInMinutes), WholeNumber("The number of minutes to wait before an automated SMS activity is marked as failed when the contact stops responding.", optional: true)),
                (nameof(OmnichannelSubjectAISettings.SmsResponseDelayInSeconds), WholeNumber("The number of seconds to wait before sending each automated SMS response.", optional: true)),
                (nameof(OmnichannelSubjectAISettings.SmsOptOutKeywords), TextList("The SMS opt-out keywords that stop automated SMS conversations and set the contact's do-not-SMS preference.")),
                (nameof(OmnichannelSubjectAISettings.EnableAgentHandoff), Flag("Whether the automated conversation may hand off to a live human agent. A handoff also requires HandoffQueueId to be set.")),
                (nameof(OmnichannelSubjectAISettings.HandoffQueueId), Text("The identifier of the Contact Center queue an escalated conversation is handed to. For SMS the human thread is owned by this queue; for phone the live call is seated in this queue and offered.")),
                (nameof(OmnichannelSubjectAISettings.HandoffOnUserRequest), Flag("Whether the AI may hand off when the customer explicitly asks for a human. This is the safe baseline trigger.")),
                (nameof(OmnichannelSubjectAISettings.HandoffOnQualifiedLead), Flag("Whether the AI may hand off once the customer is a qualified, ready lead.")),
                (nameof(OmnichannelSubjectAISettings.HandoffOnFrustration), Flag("Whether the AI may hand off when the customer is frustrated or the AI is repeatedly unable to help.")))));
}
