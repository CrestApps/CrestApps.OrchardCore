using System.Security.Claims;
using CrestApps.Core.Security;

namespace CrestApps.OrchardCore.AI.Core.Conversations;

/// <summary>
/// Says who a conversation's tools are called for on a channel where nobody signs in.
/// </summary>
public static class AIConversationCallerExtensions
{
    /// <summary>
    /// Makes the customer on the other end of a phone call or a text conversation the caller of the tools: a visitor, who
    /// holds only what every visitor of the site may do. Call it where the conversation's turn begins.
    /// </summary>
    /// <remarks>
    /// The turn may be started by a provider's webhook, by a background task, or by a staff member's request. Without this,
    /// the same conversation would run as a visitor, as nobody or as that staff member, depending on what started it. The
    /// caller is kept for the current asynchronous flow only.
    /// </remarks>
    /// <param name="userAccessor">The accessor of the current caller.</param>
    public static void SetVisitor(this IUserAccessor userAccessor)
    {
        ArgumentNullException.ThrowIfNull(userAccessor);

        userAccessor.User = new ClaimsPrincipal(new ClaimsIdentity());
    }
}
