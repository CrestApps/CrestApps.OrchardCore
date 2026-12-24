using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.AI.Access;

/// <summary>
/// Checks what the messaging workspace checks on the conversation a call names: the caller may open it and do to it what
/// the tool does, because it is theirs, waits in a queue they serve, or they may view every conversation. Sending outside
/// the queue's business hours also needs the permission for that.
/// </summary>
internal sealed class MessagingConversationPolicy : AIToolRecordPolicy<MessagingConversation>
{
    private readonly IMessagingConversationStore _conversationStore;
    private readonly IMessagingChannelResolver _channelResolver;

    /// <summary>
    /// Initializes a new instance of the <see cref="MessagingConversationPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="conversationStore">The store of the conversations.</param>
    /// <param name="channelResolver">The resolver of the enabled messaging channels.</param>
    public MessagingConversationPolicy(
        IAuthorizationService authorizationService,
        IMessagingConversationStore conversationStore,
        IMessagingChannelResolver channelResolver)
        : base(authorizationService)
    {
        _conversationStore = conversationStore;
        _channelResolver = channelResolver;
    }

    /// <inheritdoc/>
    public override Permission Permission => MessagingPermissions.UseMessagingWorkspace;

    /// <inheritdoc/>
    protected override async ValueTask<MessagingConversation> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        // A new message names its recipient, who is written to in the conversation they already have.
        if (context.ToolName == SendMessagingMessageTool.TheName && Read(context, "conversationId") is null)
        {
            return await FindByRecipientAsync(context, cancellationToken);
        }

        var (conversation, _) = await MessagingConversationLookup.FindAsync(context.Arguments, context.Services, cancellationToken);

        return conversation;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, MessagingConversation record)
    {
        if (!await AuthorizationService.AuthorizeAsync(context.User, Permission))
        {
            return false;
        }

        var operations = GetOperations(context);

        // An action the tool does not know is not one anybody may take.
        if (operations.Length == 0)
        {
            return false;
        }

        foreach (var operation in operations)
        {
            if (!await AuthorizationService.AuthorizeConversationAsync(context.User, record, operation))
            {
                return false;
            }
        }

        return context.ToolName != SendMessagingMessageTool.TheName || await MaySendNowAsync(context, record);
    }

    /// <summary>
    /// Determines whether the call may run when it names no conversation: a message to somebody who has none yet, by a user
    /// of the workspace.
    /// </summary>
    /// <param name="context">The call.</param>
    /// <returns><see langword="true"/> when the call may run without a conversation.</returns>
    protected override async Task<bool> CanRunWithoutRecordAsync(AIToolAccessContext context)
    {
        return context.ToolName == SendMessagingMessageTool.TheName &&
            Read(context, "conversationId") is null &&
            await AuthorizationService.AuthorizeAsync(context.User, Permission);
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.ToolName == SendMessagingMessageTool.TheName
            ? "The current user may not send this message. The conversation may be handled by a colleague or another queue, or its queue is closed now and the user may not send outside business hours. Use listMessagingConversations to find the user's own conversations."
            : "The current user has no such conversation that they may do this with. Use listMessagingConversations to find the right one.";
    }

    private static ConversationOperation[] GetOperations(AIToolAccessContext context)
    {
        return context.ToolName switch
        {
            GetMessagingConversationTool.TheName => [ConversationOperation.View],
            SendMessagingMessageTool.TheName => [ConversationOperation.View, ConversationOperation.Send],
            TransferMessagingConversationTool.TheName => [ConversationOperation.View, ConversationOperation.Transfer],
            UpdateMessagingConversationTool.TheName => Read(context, "action")?.ToLowerInvariant() switch
            {
                "claim" => [ConversationOperation.View, ConversationOperation.Claim],
                "snooze" => [ConversationOperation.View, ConversationOperation.Snooze],
                "close" => [ConversationOperation.View, ConversationOperation.Close],
                "open" or "markread" or "favorite" or "unfavorite" => [ConversationOperation.View],
                _ => [],
            },
            _ => throw new NotSupportedException($"The policy does not know what the tool '{context.ToolName}' does to a conversation."),
        };
    }

    private static string Read(AIToolAccessContext context, string argument)
    {
        return context.Arguments.TryGetFirstString(argument, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;
    }

    // The sending address and the recipient are resolved as the tool and the composer resolve them.
    private async Task<MessagingConversation> FindByRecipientAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var to = Read(context, "to");

        if (to is null)
        {
            return null;
        }

        var workspaceBuilder = context.Services.GetRequiredService<MessagingWorkspaceBuilder>();
        var endpointId = Read(context, "fromAddressId");

        if (endpointId is null)
        {
            var (items, _) = await workspaceBuilder.BuildEndpointOptionsAsync(null);

            endpointId = items.Count == 1 ? items[0].Value : null;
        }

        var check = await MessagingRecipientRules.CheckAsync(
            context.Services.GetRequiredService<IOmnichannelChannelEndpointManager>(),
            _channelResolver,
            context.Services.GetRequiredService<MessagingContactSearch>(),
            workspaceBuilder,
            context.User,
            endpointId,
            recipientsText: null,
            [to],
            cancellationToken);

        return check.Channel is null || check.Recipients.Count == 0
            ? null
            : await _conversationStore.FindByContactAsync(check.Channel.Name, check.Recipients[0], cancellationToken);
    }

    private async Task<bool> MaySendNowAsync(AIToolAccessContext context, MessagingConversation conversation)
    {
        if (_channelResolver.Get(conversation.Channel)?.Capabilities.ObservesQuietHours != true)
        {
            return true;
        }

        var decision = await context.Services.GetRequiredService<MessagingQuietHoursGuard>().EvaluateAsync(conversation);

        return !decision.IsQuietHours ||
            await AuthorizationService.AuthorizeAsync(context.User, MessagingPermissions.SendDuringQuietHours);
    }
}
