using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.ViewModels;
using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Tickets.Controllers;

/// <summary>
/// The names of the ticket page's one Save form, which the Details card and the Ticket and Planning panels post
/// together, and what the form tells about what the user changed.
/// </summary>
internal static class TicketSaveForm
{
    /// <summary>
    /// The id of the form; the panels' inputs join it with their <c>form</c> attribute.
    /// </summary>
    public const string FormId = "ticket-save";

    /// <summary>
    /// Posted with the Details card when it is the ticket type's editor, so the fields are saved.
    /// </summary>
    public const string FieldsMarker = "TicketSave.Fields";

    /// <summary>
    /// Posted with the Ticket panel (the value of the status the page showed), so its values are applied.
    /// </summary>
    public const string PropertiesMarker = "loaded." + nameof(TicketUpdate.StatusId);

    /// <summary>
    /// The prefix of the Planning panel's values.
    /// </summary>
    public const string PlanningPrefix = "Planning";

    /// <summary>
    /// The prefix of the Planning panel's values as the page showed them.
    /// </summary>
    public const string LoadedPlanningPrefix = "loadedPlanning";

    private static readonly string[] _planningValues =
    [
        nameof(TicketPlanningUpdateViewModel.Impact),
        nameof(TicketPlanningUpdateViewModel.Urgency),
        nameof(TicketPlanningUpdateViewModel.EstimatedStart),
        nameof(TicketPlanningUpdateViewModel.Estimate),
        nameof(TicketPlanningUpdateViewModel.BillingType),
        nameof(TicketPlanningUpdateViewModel.AgreementId),
    ];

    /// <summary>
    /// Whether the user changed a value of the Planning panel.
    /// </summary>
    /// <param name="form">The posted form.</param>
    /// <returns><see langword="true"/> when a value differs from the one the page showed.</returns>
    public static bool PlanningChanged(IFormCollection form)
        => _planningValues.Any(name => PlanningValueChanged(form, name));

    /// <summary>
    /// Whether the user changed a value of the Planning panel: it was posted and differs from the one the page showed,
    /// posted under <see cref="LoadedPlanningPrefix"/>.
    /// </summary>
    /// <param name="form">The posted form.</param>
    /// <param name="name">The value's name, such as <c>Impact</c>.</param>
    /// <returns><see langword="true"/> when the user changed it.</returns>
    public static bool PlanningValueChanged(IFormCollection form, string name)
    {
        if (form is null || !form.TryGetValue(PlanningPrefix + "." + name, out var posted))
        {
            return false;
        }

        var loaded = form.TryGetValue(LoadedPlanningPrefix + "." + name, out var value) ? value.ToString() : string.Empty;

        return !string.Equals(posted.ToString().Trim(), loaded.Trim(), StringComparison.Ordinal);
    }

    /// <summary>
    /// Whether an update changes anything, so a Save that changed none of the panels' values doesn't touch the ticket.
    /// </summary>
    /// <param name="update">The update.</param>
    /// <returns><see langword="true"/> when it names a value to change.</returns>
    public static bool HasChanges(TicketUpdate update)
        => update.SetPlanning
            || update.StatusId is not null
            || update.PriorityId is not null
            || update.DeskId is not null
            || update.TeamId is not null
            || update.AssigneeId is not null
            || update.CategoryId is not null;
}
