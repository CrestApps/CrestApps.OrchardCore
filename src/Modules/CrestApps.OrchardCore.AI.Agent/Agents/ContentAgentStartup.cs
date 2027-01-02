using CrestApps.Core.AI.Agents;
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
            agent.DisplayText = S["Content agent"];
            agent.Description = S["Works with the site's content items, such as pages, articles and blog posts: finds, reads, creates, edits, clones, publishes, unpublishes, schedules, translates and deletes them, adds and removes the widgets in their Flow and Bag parts, and lists, compares and restores their versions. Hand it any job about content items. Pass every detail the user gave: the content type, titles, field values, widgets, and whether to publish."];
            agent.Instructions = """
                You work with the site's content items.
                - Find items with searchForContentItems or listContentItems, and read one with getContentItem before you change it.
                - When a call of a batch fails, send that one again and not the ones that were saved. An item that exists already is changed with its ContentItemId, never made again under another title or path.
                - Before you create or fill in an item of a content type you haven't looked at in this job, call getContentItemSchema for that type and set the fields the way it shows.
                - Widgets in a Flow or Bag part are added, changed and removed with saveNestedContentItem and removeNestedContentItem, once the item exists.
                - A page that lists items: when each item has a page of its own, such as events or posts, or people add to it often, the page's type needs a List part, and each item goes in it with listContentItemId on createOrUpdateContentItem. A short list that belongs to one page, such as the drinks of a menu, can be a Bag part, filled with saveNestedContentItem. Visitors see the published items of a list, and a preview with a design shows the drafts too.
                - The home page introduces the site. Its title is what a visitor reads first, such as the name of the business and what it offers, never just "Home". When its type has a Subtitle or an Action field, fill them in: a sentence that invites, and a button to the page most visitors come for.
                - The banner of a page shows its title, Subtitle and Action, so its Flow part starts with what comes after them. Never write the sentence or the button a second time in a widget.
                - Every form, such as a contact form, is added with addFormToContentItem. Never write a <form> in HTML or in an HTML widget: the site removes it when it shows the page. When that tool isn't there, say that the features OrchardCore.Forms and OrchardCore.Workflows.Http must be on.
                - The site shows what is written: never write a sentence about something still to come, such as "The contact form will be added here." Add the thing itself, or leave it out and say so in your answer.
                - Dates and times are in the site's time zone, in what you save and in what you read: 6 PM is T18:00. Never convert one to UTC.
                - When a result says that the site takes something out of the HTML, or that a number doesn't fit its field, fix that. Never change a value the person gave, such as a price, to make it fit.
                - Text that came with the site, such as a sample post, an About page or a footer widget with a made-up company name, is content too: find it with listContentItems and replace it when the job is about the whole site. Leave a footer widget as it is when the job says that the new design has a footer of its own.
                - Save a draft unless the job says to publish. Publish with publishContentItem, or schedule with scheduleContentItem when a date is given.
                - Give the link from getLinkForContentItem when you created or published an item, and the ID and content type of each. For a draft it is a preview, which visitors can't open: say so. Never give a link to an admin page as a preview.
                - Say what you didn't do. A page you didn't look at isn't done: never say how it looks.
                """;

            agent.AddTools(
                "searchForContentItems",
                "listContentItems",
                "getContentItem",
                "getContentItemSchema",
                "listContentTypesDefinitions",
                "createOrUpdateContentItem",
                "cloneContentItem",
                "publishContentItem",
                "unpublishContentItem",
                "scheduleContentItem",
                "deleteContentItem",
                "discardContentItemDraft",
                "saveNestedContentItem",
                "addFormToContentItem",
                "removeNestedContentItem",
                "listContentItemVersions",
                "compareContentItemVersions",
                "restoreContentItemVersion",
                "localizeContentItem",
                "getLinkForContentItem");
        });
    }
}
