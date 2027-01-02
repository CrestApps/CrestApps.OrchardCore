using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Autoroute.Core.Model;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Routing;
using OrchardCore.Data.Documents;
using OrchardCore.Documents;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Layers.Handlers;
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

        var changes = GetChanges();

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

        await ShowChangesAsync(changes);
    }

    /// <summary>
    /// Finds what this chat message changed of the addresses of the pages and of the widgets since its last commit.
    /// </summary>
    private static List<object> GetChanges()
    {
        if (ShellScope.Current is null)
        {
            return [];
        }

        var shown = ShellScope.GetOrCreateFeature<ShownChanges>();

        return new object[]
        {
            ShellScope.Get<AutorouteStateDocument>(typeof(AutorouteStateDocument)),
            ShellScope.Get<LayerState>(typeof(LayerState)),
        }.Where(state => state is not null && shown.States.Add(state)).ToList();
    }

    /// <summary>
    /// Lets the site use the pages and widgets that were just published. Orchard Core reads them again once after the first
    /// commit of a scope and never after a later one, so the second page of a chat message would answer 404. A scope of its own
    /// starts over.
    /// </summary>
    private static async Task ShowChangesAsync(List<object> changes)
    {
        if (changes.Count == 0)
        {
            return;
        }

        await ShellScope.UsingChildScopeAsync(async scope =>
        {
            if (changes.Exists(change => change is AutorouteStateDocument) &&
                scope.ServiceProvider.GetService<IAutorouteEntries>() is { } entries)
            {
                await entries.UpdateEntriesAsync();
            }

            if (changes.Exists(change => change is LayerState) &&
                scope.ServiceProvider.GetService<IVolatileDocumentManager<LayerState>>() is { } layers)
            {
                await layers.UpdateAsync(new LayerState());
            }
        });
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

    private sealed class ShownChanges
    {
        public HashSet<object> States { get; } = new(ReferenceEqualityComparer.Instance);
    }
}
