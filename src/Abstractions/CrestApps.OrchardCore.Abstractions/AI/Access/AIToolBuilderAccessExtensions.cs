using CrestApps.Core.AI.Tooling;
using Microsoft.Extensions.AI;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Access;

/// <summary>
/// Declares who may call an AI tool in Orchard Core terms. A tool declares one rule when it is registered, and
/// CrestApps.Core checks it right before every call, so the tool does not check permissions in its own code.
/// </summary>
public static class AIToolBuilderAccessExtensions
{
    /// <summary>
    /// Declares the permission a caller needs to call the tool. Use the permission of the admin action the tool does. The
    /// tool is for the people who hold it: a visitor holds only what every visitor of the site may do, such as asking
    /// questions with NLWeb. A call nobody makes, such as a workflow's, is refused.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The permission is checked without a record. When the answer depends on the record, declare an
    /// <see cref="AIToolRecordPolicy{TRecord}"/> with <see cref="AIToolBuilder{TTool}.RequirePolicy{TPolicy}"/> instead.
    /// </para>
    /// <para>
    /// Granting a manage permission to the Anonymous or the Authenticated role is not the way to let a visitor or an MCP
    /// client use the tool: it opens the admin pages and the APIs behind that permission to all of them.
    /// </para>
    /// </remarks>
    /// <typeparam name="TTool">The tool type.</typeparam>
    /// <param name="builder">The builder of the tool.</param>
    /// <param name="permission">The permission.</param>
    /// <returns>The builder.</returns>
    public static AIToolBuilder<TTool> RequirePermission<TTool>(this AIToolBuilder<TTool> builder, Permission permission)
        where TTool : AITool
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(permission);

        return builder.RequirePermission(new PermissionRequirement(permission));
    }

    /// <summary>
    /// Declares that any signed-in user may call the tool. Obsolete: CrestApps.Core's own
    /// <c>AIToolBuilder.RequireSignedInUser()</c> hides this extension, and Orchard Core's access gate refuses an API key,
    /// an OpenID application and an AI service identity for it, because they are services, not people.
    /// </summary>
    /// <typeparam name="TTool">The tool type.</typeparam>
    /// <param name="builder">The builder of the tool.</param>
    /// <returns>The builder.</returns>
    [Obsolete("Call CrestApps.Core's AIToolBuilder.RequireSignedInUser(). Orchard Core's access gate refuses API keys, OpenID applications and AI service identities for it.")]
    public static AIToolBuilder<TTool> RequireSignedInUser<TTool>(this AIToolBuilder<TTool> builder)
        where TTool : AITool
    {
        ArgumentNullException.ThrowIfNull(builder);

        return builder.RequirePermission(SignedInUserRequirement.Instance);
    }
}
