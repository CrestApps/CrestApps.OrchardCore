using CrestApps.Core;
using System.Globalization;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Entities;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tickets.AI.Suggestions;

/// <summary>
/// Shows the AI suggestions panel on a ticket's page: the suggestions the user may ask for and the latest ones.
/// </summary>
internal sealed class TicketAISuggestionsPanelDisplayDriver : ContentPartDisplayDriver<TicketPart>
{
    private readonly ITicketAccessService _access;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public TicketAISuggestionsPanelDisplayDriver(ITicketAccessService access, IHttpContextAccessor httpContextAccessor)
    {
        _access = access;
        _httpContextAccessor = httpContextAccessor;
    }

    public override async Task<IDisplayResult> DisplayAsync(TicketPart part, BuildPartDisplayContext context)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        if (context.DisplayType != TicketsConstants.DisplayTypes.DetailAdmin
            || user is null
            || !await _access.CanAsync(user, part.ContentItem, TicketOperation.ViewAssigned, _httpContextAccessor.HttpContext.RequestAborted))
        {
            return null;
        }

        return Dynamic("AISuggestionsPanel", shape =>
        {
            shape.Properties["SubjectKind"] = TicketsConstants.RecordKind;
            shape.Properties["SubjectId"] = part.ContentItem.ContentItemId;
        }).Location(TicketsConstants.DisplayTypes.DetailAdmin, "Sidebar:8");
    }
}

/// <summary>
/// Edits a desk's AI triage threshold: from which confidence a triage applies itself.
/// </summary>
internal sealed class TicketDeskTriageDisplayDriver : DisplayDriver<TicketDesk>
{
    private static readonly LocalizationSource _aiTriageSource = LocalizationSource.Create<TicketDeskTriageDisplayDriver>("AI triage");

    internal readonly IStringLocalizer S;

    public TicketDeskTriageDisplayDriver(IStringLocalizer<TicketDeskTriageDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(TicketDesk desk, BuildEditorContext context)
        => Initialize<TicketDeskTriageViewModel>("TicketDeskTriage_Edit", model =>
        {
            var settings = desk.TryGet<TicketDeskTriageSettings>(out var current) ? current : new TicketDeskTriageSettings();

            model.AutoApply = settings.AutoApplyConfidence is not null;
            model.AutoApplyPercent = settings.AutoApplyConfidence is { } confidence ? (int)Math.Round(confidence * 100) : 90;
        }).Location(l => l.Zone("Content", "7").Card(_aiTriageSource, "81"));

    public override async Task<IDisplayResult> UpdateAsync(TicketDesk desk, UpdateEditorContext context)
    {
        var model = new TicketDeskTriageViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (model.AutoApply && model.AutoApplyPercent is < 50 or > 100)
        {
            context.Updater.ModelState.AddModelError(Prefix + "." + nameof(model.AutoApplyPercent), S["Choose a confidence from 50 to 100 percent."]);
        }
        else
        {
            desk.Put(new TicketDeskTriageSettings
            {
                AutoApplyConfidence = model.AutoApply ? Math.Round(model.AutoApplyPercent / 100m, 2) : null,
            });
        }

        return Edit(desk, context);
    }
}

/// <summary>
/// The AI triage card of a desk.
/// </summary>
public class TicketDeskTriageViewModel
{
    /// <summary>Gets or sets whether a sure enough triage applies itself.</summary>
    public bool AutoApply { get; set; }

    /// <summary>Gets or sets the confidence, in percent, from which it does.</summary>
    public int AutoApplyPercent { get; set; } = 90;

    /// <summary>Gets the percent as text.</summary>
    public string Percent => AutoApplyPercent.ToString(CultureInfo.InvariantCulture);
}
