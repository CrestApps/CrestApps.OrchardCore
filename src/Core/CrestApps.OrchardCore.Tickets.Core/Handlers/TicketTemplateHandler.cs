using System.ComponentModel.DataAnnotations;
using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Metadata;

namespace CrestApps.OrchardCore.Tickets.Core.Handlers;

/// <summary>
/// Checks a ticket template, from the editor and a recipe alike: its ticket type must be one, the lists are bounded, and
/// every child ticket has a subject.
/// </summary>
public sealed class TicketTemplateHandler : CatalogEntryHandlerBase<TicketTemplate>
{
    /// <summary>
    /// The most child tickets a template opens.
    /// </summary>
    public const int MaxChildren = 50;

    /// <summary>
    /// The most checklist items a template has.
    /// </summary>
    public const int MaxChecklistItems = 100;

    private readonly IContentDefinitionManager _contentDefinitionManager;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketTemplateHandler"/> class.
    /// </summary>
    /// <param name="contentDefinitionManager">The content definition manager.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public TicketTemplateHandler(IContentDefinitionManager contentDefinitionManager, IStringLocalizer<TicketTemplateHandler> stringLocalizer)
    {
        _contentDefinitionManager = contentDefinitionManager;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override async Task ValidatingAsync(ValidatingContext<TicketTemplate> context, CancellationToken cancellationToken = default)
    {
        var template = context.Model;

        if (string.IsNullOrWhiteSpace(template.TicketType) || !await IsTicketTypeAsync(template.TicketType))
        {
            context.Result.Fail(new ValidationResult(S["Choose the ticket type the template opens."], [nameof(TicketTemplate.TicketType)]));
        }

        foreach (var child in template.Children ?? [])
        {
            if (!string.IsNullOrWhiteSpace(child?.TicketType) && !await IsTicketTypeAsync(child.TicketType))
            {
                context.Result.Fail(new ValidationResult(S["{0} is not a ticket type.", child.TicketType], [nameof(TicketTemplate.Children)]));
            }
        }

        if (template.Children?.Any(child => child is null || string.IsNullOrWhiteSpace(child.Subject)) == true)
        {
            context.Result.Fail(new ValidationResult(S["Every child ticket needs a subject."], [nameof(TicketTemplate.Children)]));
        }

        if (template.Children?.Count > MaxChildren)
        {
            context.Result.Fail(new ValidationResult(S["A template opens {0} child tickets at most.", MaxChildren], [nameof(TicketTemplate.Children)]));
        }

        if (template.ChecklistItems?.Count > MaxChecklistItems)
        {
            context.Result.Fail(new ValidationResult(S["A checklist has {0} items at most.", MaxChecklistItems], [nameof(TicketTemplate.ChecklistItems)]));
        }

        if (template.EstimatedMinutes < 0 || template.Children?.Any(child => child?.EstimatedMinutes < 0) == true)
        {
            context.Result.Fail(new ValidationResult(S["An estimate can't be negative."], [nameof(TicketTemplate.EstimatedMinutes)]));
        }
    }

    private async Task<bool> IsTicketTypeAsync(string contentType)
        => (await _contentDefinitionManager.GetTypeDefinitionAsync(contentType.Trim()))?.Parts.Any(part => part.PartDefinition.Name == TicketsConstants.PartName) == true;
}
