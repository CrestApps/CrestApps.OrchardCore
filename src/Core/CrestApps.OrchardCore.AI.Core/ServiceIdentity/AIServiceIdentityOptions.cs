using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Options of the AI service identities: the work without a person (post-session tasks, workflow AI tasks, the MCP and
/// A2A settings keys) that acts as a role an administrator chose.
/// </summary>
public sealed class AIServiceIdentityOptions
{
    /// <summary>
    /// Gets the permissions over all records that also have a permission of each record's own, by name, and what gives a
    /// record's own permission: <c>AccessAITool</c> gives <c>AccessAITool_{name}</c> for a tool, <c>AccessAIAgent</c>
    /// gives <c>AccessAIAgent_{name}</c> for an agent and <c>QueryAnyAIProfile</c> gives <c>QueryAIProfile_{name}</c>
    /// for a profile.
    /// </summary>
    /// <remarks>
    /// A service identity acting as a role holds exactly its role's permissions, so every other permission is refused,
    /// even one another handler would grant, such as a handler that grants a permission to anyone signed in. A
    /// permission named here and checked for a record is granted when the role holds that record's own permission, and
    /// refused otherwise, whatever the Authenticated role holds. The function gets the record and returns its own
    /// permission, or <see langword="null"/> for a record it does not know, which is refused.
    /// </remarks>
    public IDictionary<string, Func<object, Permission>> RecordPermissions { get; } = new Dictionary<string, Func<object, Permission>>(StringComparer.OrdinalIgnoreCase);
}
