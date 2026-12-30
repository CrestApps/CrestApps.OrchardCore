using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.Data.Documents;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Agent;

/// <summary>
/// Writes what the tool calls of a chat message changed. They share one session, and what is cached for a site, such as its
/// content definitions, is read anew only after that session is committed: without it a content type one call makes does not
/// exist for the next one.
/// </summary>
internal static class AgentToolSession
{
    private const string KeepsOpenKey = "KeepSessionOpen";

    /// <summary>
    /// Writes the changes made so far, so the next tool call sees them.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static async Task CommitAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);

        // The document store also lets go of the documents it loaded, which the session doesn't track after it is committed, and
        // clears what is cached of them.
        if (services.GetService<IDocumentStore>() is { } documentStore)
        {
            await documentStore.CommitAsync();
        }
        else if (services.GetService<YSession>() is { } session)
        {
            await session.SaveChangesAsync(cancellationToken);
        }

        // The content manager keeps the items it loaded before that, which the session no longer tracks.
        services.GetService<IContentManagerSession>()?.Clear();
    }

    /// <summary>
    /// Writes the changes of a call, unless it is one step of another tool, which writes them once at the end.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    public static Task CommitAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        return arguments.Context?.ContainsKey(KeepsOpenKey) == true
            ? Task.CompletedTask
            : CommitAsync(arguments.Services, cancellationToken);
    }

    /// <summary>
    /// Marks a call as one step of another tool.
    /// </summary>
    /// <param name="arguments">The arguments of the call.</param>
    /// <returns>The same arguments.</returns>
    public static AIFunctionArguments AsStep(this AIFunctionArguments arguments)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        arguments.Context ??= new Dictionary<object, object>();
        arguments.Context[KeepsOpenKey] = true;

        return arguments;
    }
}
