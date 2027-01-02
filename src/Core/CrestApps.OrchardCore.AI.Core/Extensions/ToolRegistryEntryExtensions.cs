using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.AI.Core.Extensions;

internal static class ToolRegistryEntryExtensions
{
    /// <summary>
    /// Copies an entry with another way to create its tool, or another approval. The registry's own entries are never
    /// changed: the rest of the request may read them. A copy keeps who may call the tool and its kind, because the gate
    /// and the approval policy read them from it.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="create">How the copy creates the tool, or <see langword="null"/> for the entry's own.</param>
    /// <param name="requiresApproval">Whether the copy asks before each call, or <see langword="null"/> for the entry's own.</param>
    /// <returns>The copy.</returns>
    public static ToolRegistryEntry Copy(
        this ToolRegistryEntry entry,
        Func<IServiceProvider, ValueTask<AITool>> create = null,
        bool? requiresApproval = null)
        => new()
        {
            Id = entry.Id,
            Name = entry.Name,
            Description = entry.Description,
            Source = entry.Source,
            SourceId = entry.SourceId,
            RequiresApproval = requiresApproval ?? entry.RequiresApproval,
            ApprovalFloor = entry.ApprovalFloor,
            Kind = entry.Kind,
            AccessSubject = entry.AccessSubject,
            CreateAsync = create ?? entry.CreateAsync,
        };

    /// <summary>
    /// Copies an entry with its tool wrapped in another function. A tool that is not a function is created as it is.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="wrap">What wraps the tool.</param>
    /// <returns>The copy.</returns>
    public static ToolRegistryEntry Wrap(this ToolRegistryEntry entry, Func<AIFunction, AIFunction> wrap)
    {
        var create = entry.CreateAsync;

        return entry.Copy(async serviceProvider =>
        {
            var tool = await create(serviceProvider);

            return tool is AIFunction function ? wrap(function) : tool;
        });
    }
}
