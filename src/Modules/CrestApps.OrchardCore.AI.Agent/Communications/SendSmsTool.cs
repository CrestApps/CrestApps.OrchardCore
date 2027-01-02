using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Sms;

namespace CrestApps.OrchardCore.AI.Agent.Communications;

/// <summary>
/// AI tool that performs send SMS operations.
/// </summary>
public sealed class SendSmsTool : AIFunction
{
    /// <summary>
    /// The name constant.
    /// </summary>
    public const string TheName = "sendSmsMessage";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "phone": {
          "type": "string",
          "description": "This must be internationally formatted phone number starting with +. Leave it out to text the customer this phone call or text conversation is with."
        },
        "body": {
          "type": "string",
          "description": "The text message body to send."
        },
        "purpose": {
          "type": "string",
          "enum": ["Marketing", "Informational", "Transactional"],
          "description": "What the text is for: Transactional for something the person ordered, booked or asked for; Informational for other news that offers nothing; Marketing for everything else. The calling and texting laws that apply follow from it, so never call an offer anything but Marketing. Leave it out in a conversation with the customer."
        }
      },
      "additionalProperties": false,
      "required": [
        "body"
      ]
    }
    """);

    private static readonly string[] _purposes =
    [
        ConsentPurposes.Marketing,
        ConsentPurposes.Informational,
        ConsentPurposes.Transactional,
    ];

    public override string Name => TheName;

    public override string Description => "Sends an SMS message to a phone number.";

    public override JsonElement JsonSchema => _jsonSchema;

    /// <summary>
    /// Gets the additional properties for the AI function, such as strict mode configuration.
    /// </summary>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var logger = arguments.Services.GetRequiredService<ILogger<SendSmsTool>>();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' invoked.", Name);
        }

        var smsService = arguments.Services.GetRequiredService<ISmsService>();
        var phoneFormatValidator = arguments.Services.GetRequiredService<IPhoneFormatValidator>();

        // A caller without the permission, a visitor on a phone call or a text conversation included, texts only the
        // customer of this conversation, at the number the conversation has, whatever the call names.
        var recipients = await SendSmsRecipientRule.Instance.DecideAsync(arguments.Services, arguments);

        if (!recipients.IsAllowed)
        {
            return ConversationRecipientRule.Refusal;
        }

        var phone = recipients.OnlyTo;

        // On a phone call or a text thread the customer's own number is the one to text when the model names none.
        if (phone is null &&
            !arguments.TryGetFirstString("phone", out phone) &&
            AIConversationScope.Current is { Channel: AIConversationChannels.Phone or AIConversationChannels.Sms } conversation &&
            !string.IsNullOrWhiteSpace(conversation.CustomerAddress))
        {
            phone = conversation.CustomerAddress;
        }

        if (string.IsNullOrWhiteSpace(phone))
        {
            logger.LogWarning("AI tool '{ToolName}' missing required argument '{ArgumentName}'.", Name, "phone");

            return "Unable to find a phone argument in the function arguments.";
        }

        if (!arguments.TryGetFirstString("body", out var body))
        {
            logger.LogWarning("AI tool '{ToolName}' missing required argument '{ArgumentName}'.", Name, "body");

            return "Unable to find a body argument in the function arguments.";
        }

        if (!phoneFormatValidator.IsValid(phone))
        {
            logger.LogWarning("AI tool '{ToolName}' received invalid phone format '{Phone}'.", Name, phone);

            return "The given phone number must be in a international format.";
        }

        var message = new SmsMessage()
        {
            To = phone,
            Body = body,
        };

        // A text to the customer of the running call or conversation answers them. Any other is judged by what the caller
        // says it is for, and as marketing when it says nothing.
        var isToCustomer = AIConversationScope.Current is { Channel: AIConversationChannels.Phone or AIConversationChannels.Sms } current &&
            string.Equals(current.CustomerAddress, phone, StringComparison.Ordinal);

        arguments.TryGetFirstString("purpose", out var statedPurpose);

        var purpose = isToCustomer
            ? ConsentPurposes.ConversationReply
            : _purposes.FirstOrDefault(known => string.Equals(known, statedPurpose, StringComparison.OrdinalIgnoreCase)) ?? ConsentPurposes.Marketing;

        using var scope = OutboundPurposeScope.Begin(purpose, AIToolTexts.SourceKey);

        var result = await smsService.SendAsync(message, cancellationToken);

        if (result.Succeeded)
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("AI tool '{ToolName}' completed.", Name);
            }

            return "The SMS message was sent successfully.";
        }

        logger.LogWarning("AI tool '{ToolName}' failed to send SMS to '{Phone}'.", Name, phone);

        return $"The SMS message was not sent successfully due to the following: {string.Join(' ', result.Errors.Select(error => error.Message))}";
    }
}
