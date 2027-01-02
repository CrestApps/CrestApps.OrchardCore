using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.AI.Agent.ContentTypes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AI.Agent.Agents;

/// <summary>
/// Adds the Content Type Agent while the Content Types feature is on. The tools that apply a recipe and remove whole
/// definitions join when Recipes is on as well.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.ContentTypes)]
public sealed class ContentTypeAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "content-type-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContentTypeAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ContentTypeAgentStartup(IStringLocalizer<ContentTypeAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Content type agent"];
            agent.Description = S["Works with the site's content definitions: lists and reads content types, content parts and the available field types, adds, changes and removes the parts of a content type and the fields of a part, creates or updates types and parts from a recipe, deletes content types and parts, and lists the template names used to show a type. Hand it any job about content types, content parts, fields or how a type is built. Pass the type, part and field names, the field types and the settings the user gave."];
            agent.Instructions = """
                You work with the site's content types, content parts and fields.
                - Read a type with getContentTypeDefinition, or a part with getContentPartDefinition, before you change it. listContentFieldDefinitions gives the field types you can add.
                - Make a new type, or change several parts and fields, with one saveContentType call: the type can be used at once. For one part or one field, use saveContentTypePart, saveContentPartField, removeContentTypePart or removeContentPartField. Use applyContentTypeDefinitionFromRecipe only to import a recipe the person gave.
                - A type whose items are pages needs TitlePart and AutoroutePart, and FlowPart to hold widgets such as a hero, text, images or a form. A page that lists items of another type, such as drinks or events, gets a type of its own, such as DrinkMenu, with TitlePart, AutoroutePart and ListPart with the listed type in ContainedContentTypes. Never add ListPart to Page or another type that has other pages: a part is on every item of its type, and those pages would say "The list is empty". BagPart is for a short list that belongs to one page.
                - Choose the field type by what the value is, even when the job calls it a text: a date is a DateTimeField, or a DateField without a time, and a price, an amount or a count is a NumericField. A site can only sort by such a field, show what comes next and write a price with its currency. A TextField for one is refused, unless its values aren't always a date or a number: then give it keepAsText true.
                - Give a NumericField the Scale it needs: 2 for prices, 0 for whole numbers.
                - A field's type can't be changed once the field exists. When a job asks for that, say so.
                - Removing a part or a field keeps the stored values in existing items, but they are no longer edited or shown. removeContentTypeDefinition and removeContentPartDefinition remove the whole definition.
                - Before you name a template for a type, call listShapeAlternates so the name is one Orchard Core really uses.
                """;

            agent.AddTools(
                ListContentTypesDefinitionsTool.TheName,
                GetContentTypeDefinitionsTool.TheName,
                ListContentPartsDefinitionsTool.TheName,
                GetContentPartDefinitionsTool.TheName,
                ListContentFieldsTool.TheName,
                ListShapeAlternatesTool.TheName,
                SaveContentTypeTool.TheName,
                SaveContentTypePartTool.TheName,
                SaveContentPartFieldTool.TheName,
                CreateOrUpdateContentTypeDefinitionsTool.TheName,
                RemoveContentTypePartTool.TheName,
                RemoveContentPartFieldTool.TheName,
                RemoveContentTypeDefinitionsTool.TheName,
                RemoveContentPartDefinitionsTool.TheName);
        });
    }
}
