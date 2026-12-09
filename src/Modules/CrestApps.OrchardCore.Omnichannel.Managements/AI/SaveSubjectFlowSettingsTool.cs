using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Changes a subject's flow settings, which its content type's subject part settings editor holds: inbound or outbound,
/// manual or automated, the channel and address of an inbound subject, the default campaign and whether a disposition
/// is required. The rules are the editor's (<see cref="SubjectFlowSettingsRules"/>). It needs Manage subject flows and
/// Edit content types, because the settings are part of the content type. The subject's AI settings stay on the page.
/// </summary>
internal sealed class SaveSubjectFlowSettingsTool : AIFunction
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveSubjectFlowSettings";

    // Orchard Core's own permission to edit content types, checked by name.
    private static readonly Permission _editContentTypes = new("EditContentTypes", LocalizationSource.Create<SaveSubjectFlowSettingsTool>("Edit content types."), isSecurityCritical: true);

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "subjectContentType": {
          "type": "string",
          "description": "The subject content type, from listSubjectFlows."
        },
        "direction": {
          "type": "string",
          "enum": ["Outbound", "Inbound"],
          "description": "Outbound subjects are worked by agents from activity loads; inbound ones are calls, texts or e-mails that come in."
        },
        "interactionType": {
          "type": "string",
          "enum": ["Manual", "Automated"],
          "description": "For an inbound subject: worked by people or by an AI. Outbound subjects are always Manual."
        },
        "channel": {
          "type": "string",
          "description": "For an inbound subject: the channel, such as Phone, SMS or Email. Required for inbound."
        },
        "addressId": {
          "type": "string",
          "description": "For an inbound subject: the business's address it comes in on (listRecords with the kind omnichannelAddress). Required for an automated inbound subject."
        },
        "defaultCampaignId": {
          "type": "string",
          "description": "The campaign its activities take when none is given (listRecords with the kind omnichannelCampaign). An empty text clears it."
        },
        "requireDisposition": {
          "type": "boolean",
          "description": "Whether an activity of this subject is completed only with a disposition."
        }
      },
      "required": ["subjectContentType"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Changes a subject's flow settings: inbound or outbound, manual or automated, the channel and address of an inbound subject, the default campaign and whether a disposition is required. Values left out keep their current setting.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var caller = AIModuleTools.GetCaller(services);
        var authorizationService = services.GetRequiredService<IAuthorizationService>();

        if (caller is null ||
            !await authorizationService.AuthorizeAsync(caller, OmnichannelConstants.Permissions.ManageSubjectFlows) ||
            !await authorizationService.AuthorizeAsync(caller, _editContentTypes))
        {
            return AIToolCallerAuthorization.NotAllowedMessage;
        }

        var subjectContentType = AIModuleTools.ReadString(arguments, "subjectContentType");
        var definitionManager = services.GetRequiredService<IContentDefinitionManager>();
        var type = subjectContentType is null ? null : await definitionManager.GetTypeDefinitionAsync(subjectContentType);
        var part = type?.Parts.FirstOrDefault(entry => entry.PartDefinition.Name == nameof(OmnichannelSubjectPart));

        if (part is null)
        {
            return $"Nothing was saved: '{subjectContentType}' is not a subject content type. Call listSubjectFlows to see the subjects.";
        }

        if (!OmnichannelToolSupport.TryReadEnum<SubjectDirection>(arguments, "direction", out var direction) ||
            !OmnichannelToolSupport.TryReadEnum<ActivityInteractionType>(arguments, "interactionType", out var interactionType))
        {
            return "Nothing was saved: direction must be Outbound or Inbound, and interactionType Manual or Automated.";
        }

        var current = part.GetSettings<OmnichannelSubjectPartSettings>();
        var channel = arguments.ContainsKey("channel") ? AIModuleTools.ReadString(arguments, "channel") : current.Channel;
        var addressId = arguments.ContainsKey("addressId") ? AIModuleTools.ReadString(arguments, "addressId") : current.ChannelEndpointId;
        var campaignId = arguments.ContainsKey("defaultCampaignId") ? AIModuleTools.ReadString(arguments, "defaultCampaignId") : current.DefaultCampaignId;
        var requireDisposition = arguments.TryGetValue("requireDisposition", out var require) && require is not null
            ? require is JsonElement { ValueKind: JsonValueKind.True } || require is true || (require is JsonElement { ValueKind: JsonValueKind.String } text && bool.TryParse(text.GetString(), out var parsed) && parsed)
            : current.RequireDisposition;

        var channels = services.GetRequiredService<IOptions<ActivityChannelOptions>>().Value.Channels;

        if (channel is not null && !channels.ContainsKey(channel))
        {
            return $"Nothing was saved: the channel must be one of {string.Join(", ", channels.Keys)}.";
        }

        if (addressId is not null)
        {
            var endpoint = await services.GetRequiredService<ICatalog<OmnichannelChannelEndpoint>>().FindByIdAsync(addressId, cancellationToken);

            if (endpoint is null || (channel is not null && !endpoint.HasCapability(channel)))
            {
                return $"Nothing was saved: no address with the ID '{addressId}' can be used for {channel ?? "this subject"}. Use listRecords with the kind omnichannelAddress to find one.";
            }
        }

        if (campaignId is not null && await services.GetRequiredService<ICatalog<OmnichannelCampaign>>().FindByIdAsync(campaignId, cancellationToken) is null)
        {
            return $"Nothing was saved: no campaign has the ID '{campaignId}'. Use listRecords with the kind omnichannelCampaign to find it.";
        }

        var (settings, errors) = services.GetRequiredService<SubjectFlowSettingsRules>().Build(
            direction ?? current.Direction,
            interactionType ?? current.InteractionType,
            channel,
            addressId,
            campaignId,
            requireDisposition);

        if (errors.Count > 0)
        {
            return "Nothing was saved: " + string.Join(" ", errors.Select(error => error.Message.Value));
        }

        await definitionManager.AlterTypeDefinitionAsync(type.Name, builder => builder
            .WithPart(part.Name, part.PartDefinition.Name, partBuilder => partBuilder.WithSettings(settings)));

        return AIModuleTools.Json(new
        {
            saved = new
            {
                subjectContentType = type.Name,
                direction = settings.Direction.ToString(),
                interactionType = settings.InteractionType.ToString(),
                channel = settings.Channel,
                addressId = settings.ChannelEndpointId,
                defaultCampaignId = settings.DefaultCampaignId,
                requireDisposition = settings.RequireDisposition,
            },
            note = "New activities of this subject take these settings; activities already created keep theirs.",
        });
    }
}
