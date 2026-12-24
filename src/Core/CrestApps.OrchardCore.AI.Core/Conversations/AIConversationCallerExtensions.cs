using System.Security.Claims;
using CrestApps.Core.Security;

namespace CrestApps.OrchardCore.AI.Core.Conversations;

/// <summary>
/// Says who a conversation's tools are called for on a channel where nobody signs in.
/// </summary>
public static class AIConversationCallerExtensions
{
    /// <summary>
    /// Makes the customer on the other end of a phone call or a text conversation the caller of the tools, for as long as
    /// the returned scope is open: a visitor, who holds only what every visitor of the site may do. Open it where the
    /// conversation's turn begins and dispose of it where the turn ends.
    /// </summary>
    /// <remarks>
    /// A scope wins over any principal the accessor would otherwise return, including one of a scope opened around this
    /// one (a service identity's, or a person's), so every tool offered and called in the turn is checked for a visitor.
    /// </remarks>
    /// <param name="userAccessor">The accessor of the current caller.</param>
    /// <returns>The scope; disposing of it gives the caller back.</returns>
    public static IDisposable BeginVisitorScope(this IUserAccessor userAccessor)
    {
        ArgumentNullException.ThrowIfNull(userAccessor);

        return userAccessor.BeginScope(new ClaimsPrincipal(new ClaimsIdentity()));
    }

    /// <summary>
    /// Makes the customer on the other end of a phone call or a text conversation the caller of the tools: a visitor, who
    /// holds only what every visitor of the site may do. Prefer <see cref="BeginVisitorScope"/>: a scope opened around
    /// this call, such as a service identity's, still wins over the user it sets.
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
