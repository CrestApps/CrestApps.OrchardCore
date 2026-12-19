using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Core.Conversations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Agent.Communications;

/// <summary>
/// The rule of a tool that sends a message: a caller who holds <see cref="Permission"/> sends to anyone, and any other
/// caller, a visitor on a phone call or a text conversation included, only to the customer of the conversation the call
/// runs in, read from the conversation and never from the arguments.
/// </summary>
/// <remarks>
/// The tools check this themselves, and are registered with <c>AnonymousSafe()</c>, because CrestApps.Core refuses a caller
/// who is not signed in before a <c>RequirePolicy</c> policy runs, and phone and SMS customers are not signed in. Phase 1
/// of the AI tool security work moves this rule to a policy that can decide for visitors.
/// </remarks>
internal abstract class ConversationRecipientRule
{
    /// <summary>
    /// The same sentence for every refusal, so it tells nothing about the conversation or the address.
    /// </summary>
    public const string Refusal = "It can only send to the customer of this conversation. Tell the user that the message was not sent.";

    /// <summary>
    /// Gets the permission that lets a caller send to anyone.
    /// </summary>
    public abstract Permission Permission { get; }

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

    /// <summary>
    /// Decides whom a call may send to.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="arguments">The arguments of the call.</param>
    /// <returns>The decision.</returns>
    public async Task<ConversationRecipientDecision> DecideAsync(IServiceProvider services, AIFunctionArguments arguments)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(arguments);

        if (await services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(GetCaller(services), Permission))
        {
            return ConversationRecipientDecision.Anyone;
        }

        if (AIConversationScope.Current is not { } conversation ||
            !IsChannel(conversation.Channel) ||
            string.IsNullOrWhiteSpace(conversation.CustomerAddress))
        {
            return ConversationRecipientDecision.Refused;
        }

        foreach (var name in MoreRecipientArguments)
        {
            if (arguments.TryGetFirstString(name, out var value) && !string.IsNullOrWhiteSpace(value))
            {
                return ConversationRecipientDecision.Refused;
            }
        }

        if (arguments.TryGetFirstString(RecipientArgument, out var requested) &&
            !string.IsNullOrWhiteSpace(requested) &&
            !IsSameAddress(requested.Trim(), conversation.CustomerAddress.Trim()))
        {
            return ConversationRecipientDecision.Refused;
        }

        return ConversationRecipientDecision.Only(conversation.CustomerAddress.Trim());
    }

    // The caller the invocation runs as: the chat hubs and the phone and SMS channels publish it through IUserAccessor, which
    // falls back to the request's user. A visitor is a principal who is not signed in, which holds the permissions of the
    // Anonymous role.
    private static ClaimsPrincipal GetCaller(IServiceProvider services)
        => services.GetService<IUserAccessor>()?.User
            ?? services.GetService<IHttpContextAccessor>()?.HttpContext?.User
            ?? new ClaimsPrincipal(new ClaimsIdentity());
}

/// <summary>
/// Whom a call to a tool that sends a message may send to.
/// </summary>
/// <param name="IsAllowed">Whether the call may send at all.</param>
/// <param name="OnlyTo">The only address the call may send to, or <see langword="null"/> when it may send to anyone.</param>
internal sealed record ConversationRecipientDecision(bool IsAllowed, string OnlyTo)
{
    /// <summary>
    /// The call may send to anyone.
    /// </summary>
    public static readonly ConversationRecipientDecision Anyone = new(true, null);

    /// <summary>
    /// The call may not send.
    /// </summary>
    public static readonly ConversationRecipientDecision Refused = new(false, null);

    /// <summary>
    /// The call may send only to the customer of the conversation.
    /// </summary>
    /// <param name="address">The customer's address.</param>
    /// <returns>The decision.</returns>
    public static ConversationRecipientDecision Only(string address) => new(true, address);
}

/// <summary>
/// The rule of <c>sendSmsMessage</c>: <see cref="CommunicationToolPermissions.SendSms"/> texts any number; without it,
/// only the customer of the current phone call or text conversation.
/// </summary>
internal sealed class SendSmsRecipientRule : ConversationRecipientRule
{
    public static readonly SendSmsRecipientRule Instance = new();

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
internal sealed class SendEmailRecipientRule : ConversationRecipientRule
{
    public static readonly SendEmailRecipientRule Instance = new();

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
