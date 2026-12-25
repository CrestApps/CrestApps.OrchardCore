using CrestApps.OrchardCore.Tickets.Changes.Indexes;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Settings;
using OrchardCore.Data.Migration;
using OrchardCore.Title.Models;

namespace CrestApps.OrchardCore.Tickets.Changes.Migrations;

/// <summary>
/// Creates the change index, the Change part and the Change ticket type.
/// </summary>
internal sealed class ChangeMigrations : DataMigration
{
    private readonly IContentDefinitionManager _contentDefinitionManager;

    public ChangeMigrations(IContentDefinitionManager contentDefinitionManager)
    {
        _contentDefinitionManager = contentDefinitionManager;
    }

    /// <summary>
    /// Creates the table, the part and the type.
    /// </summary>
    /// <returns>The migration version.</returns>
    public async Task<int> CreateAsync()
    {
        await ChangeIndexSchema.CreateAsync(SchemaBuilder);

        await _contentDefinitionManager.AlterPartDefinitionAsync(TicketsCmdbConstants.Changes.PartName, part => part
            .Attachable()
            .WithDisplayName("Change")
            .WithDescription("Makes a ticket type a change type: its tickets are changes, with a type, a risk scored from a questionnaire, plans, a planned window, CAB approval and a change calendar."));

        if (await _contentDefinitionManager.GetTypeDefinitionAsync(TicketsCmdbConstants.Changes.ContentType) is null)
        {
            await _contentDefinitionManager.AlterTypeDefinitionAsync(TicketsCmdbConstants.Changes.ContentType, type => type
                .WithDisplayName("Change")
                .Stereotype(TicketsConstants.Stereotype)
                .Listable(false)
                .Creatable(false)
                .WithPart<TitlePart>(part => part
                    .WithDisplayName("Subject")
                    .WithPosition("1")
                    .WithSettings(new TitlePartSettings { Options = TitlePartOptions.EditableRequired }))
                .WithPart(TicketsConstants.PartName, part => part.WithPosition("2"))
                .WithPart(TicketsCmdbConstants.Changes.PartName, part => part.WithPosition("3")));
        }

        return 1;
    }
}
