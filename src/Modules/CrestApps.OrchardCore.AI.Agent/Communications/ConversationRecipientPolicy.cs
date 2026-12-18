using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.Conversations;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Communications;

/// <summary>
/// The rule of a tool that sends a message: a caller who holds <see cref="AIToolPermissionPolicy.Permission"/> sends to
/// anyone, and any other caller only to the customer of the conversation the call runs in, read from the channel and
/// never from the arguments. The tool gets that address as the authorized <see cref="AIConversationRecipient"/>.
/// </summary>
/// <remarks>
/// A visitor who is not signed in, such as an SMS or phone customer, is refused before any policy runs, so the
/// conversation branch serves signed-in callers only.
/// </remarks>
internal abstract class ConversationRecipientPolicy : AIToolPermissionPolicy
{
    // The same sentence for every refusal, so it tells nothing about the conversation or the address.
    private const string Refusal = "It can only send to the customer of this conversation. Tell the user that the message was not sent.";

    protected ConversationRecipientPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <summary>
    /// Gets the argument that names the recipient.
    /// </summary>
    protected abstract string RecipientArgument { get; }

    /// <summary>
    /// Gets the arguments that would add more recipients. A caller without the permission may not use them.
    /// </summary>
    protected virtual IReadOnlyList<string> MoreRecipientArguments => [];

    /// <summary>
    /// Determines whether the conversation's channel has addresses this tool sends to.
    /// </summary>
    /// <param name="channel">The channel of the conversation.</param>
    /// <returns><see langword="true"/> when the customer's address on the channel is one the tool sends to.</returns>
    protected abstract bool IsChannel(string channel);

    /// <summary>
    /// Determines whether two addresses are the same.
    /// </summary>
    /// <param name="requested">The address the call names.</param>
    /// <param name="customer">The customer's address.</param>
    /// <returns><see langword="true"/> when they are the same address.</returns>
    protected abstract bool IsSameAddress(string requested, string customer);

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.User is not null && await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return AIToolAccessDecision.Allow();
        }

        if (AIConversationScope.Current is not { } conversation ||
            !IsChannel(conversation.Channel) ||
            string.IsNullOrWhiteSpace(conversation.CustomerAddress))
        {
            return AIToolAccessDecision.Refuse(Refusal);
        }

        foreach (var name in MoreRecipientArguments)
        {
            if (context.Arguments.TryGetFirstString(name, out var value) && !string.IsNullOrWhiteSpace(value))
            {
                return AIToolAccessDecision.Refuse(Refusal);
            }
        }

        if (context.Arguments.TryGetFirstString(RecipientArgument, out var requested) &&
            !string.IsNullOrWhiteSpace(requested) &&
            !IsSameAddress(requested.Trim(), conversation.CustomerAddress.Trim()))
        {
            return AIToolAccessDecision.Refuse(Refusal);
        }

        return AIToolAccessDecision.Allow(new AIConversationRecipient(conversation.CustomerAddress.Trim()));
    }
}

/// <summary>
/// The rule of <c>sendSmsMessage</c>: <see cref="CommunicationToolPermissions.SendSms"/> texts any number; without it,
/// only the customer of the current phone call or text conversation.
/// </summary>
internal sealed class SendSmsToolPolicy : ConversationRecipientPolicy
{
    public SendSmsToolPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => CommunicationToolPermissions.SendSms;

    /// <inheritdoc/>
    protected override string RecipientArgument => "phone";

    /// <inheritdoc/>
    protected override bool IsChannel(string channel)
        => channel is AIConversationChannels.Phone or AIConversationChannels.Sms;

    /// <inheritdoc/>
    protected override bool IsSameAddress(string requested, string customer)
    {
        var requestedDigits = Digits(requested);

        return requestedDigits.Length > 0 && string.Equals(requestedDigits, Digits(customer), StringComparison.Ordinal);
    }

    private static string Digits(string value)
        => string.Concat(value.Where(char.IsAsciiDigit));
}

/// <summary>
/// The rule of <c>sendEmail</c>: <see cref="CommunicationToolPermissions.SendEmail"/> sends to any address; without it,
/// only to the customer of the current e-mail conversation, with no copies.
/// </summary>
internal sealed class SendEmailToolPolicy : ConversationRecipientPolicy
{
    public SendEmailToolPolicy(IAuthorizationService authorizationService)
        : base(authorizationService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => CommunicationToolPermissions.SendEmail;

    /// <inheritdoc/>
    protected override string RecipientArgument => "to";

    /// <inheritdoc/>
    protected override IReadOnlyList<string> MoreRecipientArguments => ["cc", "bcc"];

    /// <inheritdoc/>
    protected override bool IsChannel(string channel)
        => channel is AIConversationChannels.Email;

    /// <inheritdoc/>
    protected override bool IsSameAddress(string requested, string customer)
        => string.Equals(requested, customer, StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// The only address a tool that sends a message may use, because its caller may send only to the customer of the
/// conversation.
/// </summary>
/// <param name="Address">The customer's address on the conversation's channel.</param>
internal sealed record AIConversationRecipient(string Address);
