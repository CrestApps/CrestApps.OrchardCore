using CrestApps.OrchardCore.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Content Agent while the Contents feature is on. It carries the content item tools; the ones for scheduling,
/// widgets and translations join when their features are on.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Contents)]
public sealed class ContentAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "content-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ContentAgentStartup(IStringLocalizer<ContentAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Content Agent"];
            agent.Description = S["Works with the site's content items, such as pages, articles and blog posts: finds, reads, creates, edits, clones, publishes, unpublishes, schedules, translates and deletes them, adds and removes the widgets in their Flow and Bag parts, and lists, compares and restores their versions. Hand it any job about content items. Pass every detail the user gave: the content type, titles, field values, widgets, and whether to publish."];
            agent.Instructions = """
                You work with the site's content items.
                - Find items with searchForContentItems or listContentItems, and read one with getContentItem before you change it.
                - Before you create or fill in an item of a content type you haven't looked at in this job, call getContentItemSchema for that type and set the fields the way it shows.
                - Widgets in a Flow or Bag part are added, changed and removed with saveNestedContentItem and removeNestedContentItem, once the item exists.
                - Save a draft unless the job says to publish. Publish with publishContentItem, or schedule with scheduleContentItem when a date is given.
                - Give the link from getLinkForContentItem when you created or published an item.
                """;

            agent.AddTools(
                "searchForContentItems",
                "listContentItems",
                "getContentItem",
                "getContentItemSchema",
                "getSampleContentItemForContentType",
                "listContentTypesDefinitions",
                "createOrUpdateContentItem",
                "cloneContentItem",
                "publishContentItem",
                "unpublishContentItem",
                "scheduleContentItem",
                "deleteContentItem",
                "discardContentItemDraft",
                "saveNestedContentItem",
                "removeNestedContentItem",
                "listContentItemVersions",
                "compareContentItemVersions",
                "restoreContentItemVersion",
                "localizeContentItem",
                "getLinkForContentItem");
        });
    }
}
