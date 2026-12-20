namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Options of the AI service identities: the work without a person (post-session tasks, workflow AI tasks, the MCP and
/// A2A settings keys) that acts as a role an administrator chose.
/// </summary>
public sealed class AIServiceIdentityOptions
{
    /// <summary>
    /// Gets the names of the permissions that are checked for a record by a handler that grants them only when the caller
    /// holds that record's own permission, which it asks for again: <c>AccessAITool</c> for a tool
    /// (<c>AccessAITool_{name}</c>), <c>AccessAIAgent</c> for an agent and <c>QueryAnyAIProfile</c> for a profile.
    /// </summary>
    /// <remarks>
    /// A service identity acting as a role holds exactly its role's permissions, so every other permission is refused,
    /// even one another handler would grant, such as a handler that grants a permission to anyone signed in. For a
    /// permission named here and checked for a record, it is left to the record's handler, whose second question is
    /// answered by the role alone. Add a permission only when its handler works that way.
    /// </remarks>
    public ISet<string> RecordPermissions { get; } = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
}
