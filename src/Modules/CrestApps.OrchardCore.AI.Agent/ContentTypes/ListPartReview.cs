using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Lists.Models;
using YesSql;
using YSession = YesSql.ISession;

namespace CrestApps.OrchardCore.AI.Agent.ContentTypes;

/// <summary>
/// A part belongs to a content type and not to one item, so a list put on the type of the site's pages shows on every page,
/// most of them with "The list is empty".
/// </summary>
internal static class ListPartReview
{
    /// <summary>
    /// The argument that says every item of the type is meant to have a list.
    /// </summary>
    public const string OnEveryItemArgument = "onEveryItem";

    // The type Orchard Core's recipes make for pages, which gets its pages later when a site is built from its types up.
    private const string PageTypeName = "Page";

    /// <summary>
    /// Finds what is wrong with attaching a part to a content type.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="type">The content type.</param>
    /// <param name="partName">The name of the part.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The mistake, or <see langword="null"/> when there is none.</returns>
    public static async Task<string> FindMistakeAsync(IServiceProvider services, ContentTypeDefinition type, string partName, CancellationToken cancellationToken)
    {
        if (partName != nameof(ListPart))
        {
            return null;
        }

        // A type with one item can be the page made for the list.
        if (!string.Equals(type.Name, PageTypeName, StringComparison.OrdinalIgnoreCase) &&
            (services.GetService<YSession>() is not { } session ||
            await session.Query<ContentItem, ContentItemIndex>(index => index.ContentType == type.Name && index.Latest).CountAsync(cancellationToken) < 2))
        {
            return null;
        }

        return $"this would put a list on every '{type.Name}', and the ones that list nothing would say \"The list is empty\". " +
            $"Make a type of its own for the page with the list, such as EventList for events, with TitlePart, AutoroutePart and ListPart, and create one item of it. " +
            $"Only when the user wants a list on every '{type.Name}', call again with {OnEveryItemArgument} set to true.";
    }
}
