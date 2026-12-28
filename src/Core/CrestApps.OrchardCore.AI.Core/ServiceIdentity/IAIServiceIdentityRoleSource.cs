using CrestApps.Core.AI.Tooling;

namespace CrestApps.OrchardCore.AI.Core.ServiceIdentity;

/// <summary>
/// Reads the role that a kind of work without a person acts as from where its settings are kept, such as the post-session
/// settings of an AI profile. A module that owns such settings registers one.
/// </summary>
public interface IAIServiceIdentityRoleSource
{
    /// <summary>
    /// Gets the role the work acts as.
    /// </summary>
    /// <param name="context">The work.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The role, or <see langword="null"/> when this source does not know the work or it acts as a visitor.</returns>
    ValueTask<string> GetRoleNameAsync(AIServiceIdentityContext context, CancellationToken cancellationToken = default);
}
