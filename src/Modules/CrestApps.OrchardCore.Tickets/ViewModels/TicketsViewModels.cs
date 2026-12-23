using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Tickets.ViewModels;

/// <summary>
/// The search, pickers and rows of the ticket list.
/// </summary>
public sealed class TicketsListViewModel
{
    /// <summary>
    /// Gets or sets whether the user may open a ticket on any desk.
    /// </summary>
    [BindNever]
    public bool CanCreate { get; set; }

    /// <summary>
    /// Gets or sets whether the user may open a ticket from a ticket template.
    /// </summary>
    [BindNever]
    public bool CanCreateFromTemplate { get; set; }

    /// <summary>
    /// Gets or sets the search text: a ticket number or words of the subject.
    /// </summary>
    public string Q { get; set; }

    /// <summary>
    /// Gets or sets the saved view the list starts from.
    /// </summary>
    public string ViewId { get; set; }

    /// <summary>
    /// Gets or sets the state picker: open, solved, closed or all.
    /// </summary>
    public string State { get; set; }

    /// <summary>
    /// Gets or sets the status picker.
    /// </summary>
    public string StatusId { get; set; }

    /// <summary>
    /// Gets or sets the desk picker.
    /// </summary>
    public string DeskId { get; set; }

    /// <summary>
    /// Gets or sets the account whose tickets are listed, from the account's Tickets tab.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the name of <see cref="AccountId"/>, when the user may see the account.
    /// </summary>
    [BindNever]
    public string AccountName { get; set; }

    /// <summary>
    /// Gets or sets the priority picker.
    /// </summary>
    public string PriorityId { get; set; }

    /// <summary>
    /// Gets or sets the team picker.
    /// </summary>
    public string TeamId { get; set; }

    /// <summary>
    /// Gets or sets the assignee picker: <see cref="TicketAssignees.Me"/>, <see cref="TicketAssignees.Unassigned"/> or a
    /// user id.
    /// </summary>
    public string Assignee { get; set; }

    /// <summary>
    /// Gets or sets the ticket type picker.
    /// </summary>
    public string ContentType { get; set; }

    /// <summary>
    /// Gets or sets the category picker: a category and those below it.
    /// </summary>
    public string CategoryId { get; set; }

    /// <summary>
    /// Gets or sets the service-level picker: breached or soon.
    /// </summary>
    public string Due { get; set; }

    /// <summary>
    /// Gets or sets the sort.
    /// </summary>
    public string Sort { get; set; }

    /// <summary>
    /// Gets or sets the options of the pickers.
    /// </summary>
    [BindNever]
    public TicketsListOptions Options { get; set; } = new();

    /// <summary>
    /// Gets or sets the bulk actions offered.
    /// </summary>
    [BindNever]
    public List<SelectListItem> BulkActions { get; set; } = [];

    /// <summary>
    /// Gets or sets the rows.
    /// </summary>
    [BindNever]
    public AdminListContext<TicketRow> List { get; set; }
}

/// <summary>
/// The options of the ticket list's pickers.
/// </summary>
public sealed class TicketsListOptions
{
    /// <summary>
    /// Gets or sets the saved views the user may use.
    /// </summary>
    public List<SelectListItem> Views { get; set; } = [];

    /// <summary>
    /// Gets or sets the statuses.
    /// </summary>
    public List<SelectListItem> Statuses { get; set; } = [];

    /// <summary>
    /// Gets or sets the desks the user may view.
    /// </summary>
    public List<SelectListItem> Desks { get; set; } = [];

    /// <summary>
    /// Gets or sets the priorities.
    /// </summary>
    public List<SelectListItem> Priorities { get; set; } = [];

    /// <summary>
    /// Gets or sets the teams.
    /// </summary>
    public List<SelectListItem> Teams { get; set; } = [];

    /// <summary>
    /// Gets or sets the ticket types.
    /// </summary>
    public List<SelectListItem> Types { get; set; } = [];

    /// <summary>
    /// Gets or sets the categories of every ticket type, indented under the category above.
    /// </summary>
    public List<SelectListItem> Categories { get; set; } = [];
}

/// <summary>
/// A row of the ticket list.
/// </summary>
public sealed class TicketRow
{
    /// <summary>
    /// Gets or sets the ticket.
    /// </summary>
    public ContentItem Ticket { get; set; }

    /// <summary>
    /// Gets or sets whether the user may edit the ticket's fields.
    /// </summary>
    public bool CanEdit { get; set; }

    /// <summary>
    /// Gets or sets whether the ticket holds protected information (its lock badge).
    /// </summary>
    public bool HasProtectedInformation { get; set; }

    /// <summary>
    /// Gets or sets the ticket's part.
    /// </summary>
    public TicketPart Part { get; set; }

    /// <summary>
    /// Gets or sets its status.
    /// </summary>
    public TicketStatus Status { get; set; }

    /// <summary>
    /// Gets or sets its priority.
    /// </summary>
    public TicketPriority Priority { get; set; }

    /// <summary>
    /// Gets or sets its desk's name.
    /// </summary>
    public string DeskName { get; set; }

    /// <summary>
    /// Gets or sets its team's name.
    /// </summary>
    public string TeamName { get; set; }

    /// <summary>
    /// Gets or sets its assignee's name.
    /// </summary>
    public string AssigneeName { get; set; }

    /// <summary>
    /// Gets or sets its requester's name.
    /// </summary>
    public string RequesterName { get; set; }

    /// <summary>
    /// Gets or sets the time the list was built.
    /// </summary>
    public DateTime NowUtc { get; set; }
}

/// <summary>
/// The page that asks which kind of ticket to create, before the form.
/// </summary>
public sealed class TicketTypeChoiceViewModel
{
    /// <summary>
    /// Gets or sets the ticket types the user may create.
    /// </summary>
    public IReadOnlyList<TicketTypeChoice> Types { get; set; } = [];

    /// <summary>
    /// Gets or sets the requester the ticket is for, carried to the form.
    /// </summary>
    public string Requester { get; set; }

    /// <summary>
    /// Gets or sets the account the ticket is for, carried to the form.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the messaging conversation the ticket starts from, carried to the form.
    /// </summary>
    public string Conversation { get; set; }
}

/// <summary>
/// A ticket type to choose before the new ticket form.
/// </summary>
/// <param name="Value">The type's technical name.</param>
/// <param name="Text">Its display name.</param>
/// <param name="Description">What it is for, if the type says.</param>
public sealed record TicketTypeChoice(string Value, string Text, string Description);

/// <summary>
/// The new-ticket page: the ticket type's editor and the ticket's own values.
/// </summary>
public class TicketCreateViewModel
{
    /// <summary>
    /// Gets or sets the category.
    /// </summary>
    public string CategoryId { get; set; }

    /// <summary>
    /// Gets or sets the categories of the ticket type, for the picker; none when it has no categories.
    /// </summary>
    [BindNever]
    public List<CrestApps.OrchardCore.ContentFields.Taxonomies.CascadingPickerItem> Categories { get; set; } = [];

    /// <summary>
    /// Gets or sets whether a category must be chosen.
    /// </summary>
    [BindNever]
    public bool CategoryRequired { get; set; }

    /// <summary>
    /// Gets or sets the messaging conversation the ticket follows up, if any; the ticket links to it.
    /// </summary>
    public string ConversationId { get; set; }

    /// <summary>
    /// Gets or sets the ticket template the ticket is opened from, if any: its starting status, checklist and child tickets
    /// come with it.
    /// </summary>
    public string TemplateId { get; set; }

    /// <summary>
    /// Gets or sets the ticket type.
    /// </summary>
    public string ContentType { get; set; }

    /// <summary>
    /// Gets or sets the subject.
    /// </summary>
    public string Subject { get; set; }

    /// <summary>
    /// Gets or sets the first message.
    /// </summary>
    public string Body { get; set; }

    /// <summary>
    /// Gets or sets the label of a protected item given with the ticket, if any.
    /// </summary>
    public string ProtectedLabel { get; set; }

    /// <summary>
    /// Gets or sets the secret of a protected item given with the ticket. It is never sent back to the form.
    /// </summary>
    public string ProtectedValue { get; set; }

    /// <summary>
    /// Gets or sets the desk.
    /// </summary>
    public string DeskId { get; set; }

    /// <summary>
    /// Gets or sets the priority.
    /// </summary>
    public string PriorityId { get; set; }

    /// <summary>
    /// Gets or sets the requester, as <c>Kind:Id</c>.
    /// </summary>
    public string Requester { get; set; }

    /// <summary>
    /// Gets or sets the requester's name, for one no party source knows.
    /// </summary>
    public string RequesterName { get; set; }

    /// <summary>
    /// Gets or sets the requester's e-mail, for one no party source knows.
    /// </summary>
    public string RequesterEmail { get; set; }

    /// <summary>
    /// Gets or sets the account the ticket is for.
    /// </summary>
    public string AccountId { get; set; }

    /// <summary>
    /// Gets or sets the ticket types the user may create.
    /// </summary>
    [BindNever]
    public List<SelectListItem> Types { get; set; } = [];

    /// <summary>
    /// Gets or sets the desks the user may create tickets in.
    /// </summary>
    [BindNever]
    public List<SelectListItem> Desks { get; set; } = [];

    /// <summary>
    /// Gets or sets the priorities.
    /// </summary>
    [BindNever]
    public List<SelectListItem> Priorities { get; set; } = [];

    /// <summary>
    /// Gets or sets the editor of the ticket type's fields. It is the ticket type's content editor, which is not grouped
    /// in cards.
    /// </summary>
    [BindNever]
    public IShape Editor { get; set; }

    /// <summary>
    /// Gets or sets the cards above the ticket type's fields (who it is for, where it goes), built by the display drivers
    /// of <see cref="TicketCreateViewModel"/>.
    /// </summary>
    [BindNever]
    public IShape RequestEditor { get; set; }

    /// <summary>
    /// Gets or sets the cards below the ticket type's fields (the first message, protected information), built by the
    /// display drivers of <see cref="TicketCreateViewModel"/>.
    /// </summary>
    [BindNever]
    public IShape MessageEditor { get; set; }

    /// <summary>
    /// Gets or sets whether files can be attached.
    /// </summary>
    [BindNever]
    public bool CanAttach { get; set; }
}

/// <summary>
/// The ticket page.
/// </summary>
public sealed class TicketPageViewModel
{
    /// <summary>
    /// Gets or sets the ticket's protected items, without their values.
    /// </summary>
    public IReadOnlyList<TicketProtectedItem> ProtectedItems { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the user may add protected information.
    /// </summary>
    public bool CanAddProtected { get; set; }

    /// <summary>
    /// Gets or sets whether the user may show (after their password) and remove protected information.
    /// </summary>
    public bool CanViewProtected { get; set; }

    /// <summary>
    /// Gets or sets the protected values, while the user's confirmed password lets them see them; otherwise <see langword="null"/>.
    /// </summary>
    public IReadOnlyList<TicketProtectedValue> ProtectedValues { get; set; }

    /// <summary>
    /// Gets or sets the Details card's editor (the ticket type's title and fields), for a user who may edit the ticket.
    /// </summary>
    public IShape Editor { get; set; }

    /// <summary>
    /// Gets or sets the fields that apply to the ticket and hold no value, shown as not set to a user who may only view.
    /// </summary>
    public IReadOnlyList<global::CrestApps.OrchardCore.ContentFields.Conditions.ContentFieldState> EmptyFields { get; set; } = [];

    /// <summary>
    /// Gets or sets the ticket.
    /// </summary>
    public ContentItem Ticket { get; set; }

    /// <summary>
    /// Gets or sets the ticket's part.
    /// </summary>
    public TicketPart Part { get; set; }

    /// <summary>
    /// Gets or sets its status.
    /// </summary>
    public TicketStatus Status { get; set; }

    /// <summary>
    /// Gets or sets its priority.
    /// </summary>
    public TicketPriority Priority { get; set; }

    /// <summary>
    /// Gets or sets the ticket's display, built by the display drivers: its fields and the panels other modules add.
    /// </summary>
    public IShape Display { get; set; }

    /// <summary>
    /// Gets or sets the statuses a reply can set.
    /// </summary>
    public List<SelectListItem> Statuses { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the user may reply to the requester.
    /// </summary>
    public bool CanReply { get; set; }

    /// <summary>
    /// Gets or sets whether the user may add internal notes.
    /// </summary>
    public bool CanNote { get; set; }

    /// <summary>
    /// Gets or sets whether the user may edit the ticket's fields.
    /// </summary>
    public bool CanEdit { get; set; }

    /// <summary>
    /// Gets or sets whether the user may change the ticket's team and assignee.
    /// </summary>
    public bool CanAssign { get; set; }

    /// <summary>
    /// Gets or sets the name of the ticket's type, such as Incident.
    /// </summary>
    public string TypeName { get; set; }

    /// <summary>
    /// Gets or sets whether the user may merge the ticket into another.
    /// </summary>
    public bool CanMerge { get; set; }

    /// <summary>
    /// Gets or sets whether the user may delete the ticket.
    /// </summary>
    public bool CanDelete { get; set; }

    /// <summary>
    /// Gets or sets whether files can be attached.
    /// </summary>
    public bool CanAttach { get; set; }

    /// <summary>
    /// Gets or sets whether the ticket can't change any more (closed or merged).
    /// </summary>
    public bool IsReadOnly { get; set; }

    /// <summary>
    /// Gets or sets the named actions the user can run on the ticket (workflows that start with Ticket Action Requested).
    /// </summary>
    public IReadOnlyList<string> Actions { get; set; } = [];

    /// <summary>
    /// Gets or sets the reply templates the composer offers, filled in for the ticket.
    /// </summary>
    public IReadOnlyList<TicketReplyTemplate> ReplyTemplates { get; set; } = [];

    /// <summary>
    /// Gets or sets the text a refused reply kept.
    /// </summary>
    public string Draft { get; set; }

    /// <summary>
    /// Gets or sets whether the kept draft was an internal note.
    /// </summary>
    public bool DraftIsInternal { get; set; }

    /// <summary>
    /// Gets or sets the status chosen with the kept draft.
    /// </summary>
    public string DraftStatusId { get; set; }

    /// <summary>
    /// Gets or sets whether the user may set a status when sending.
    /// </summary>
    public bool CanSetStatus { get; set; }

    /// <summary>
    /// Gets or sets whether the user may see the ticket this one was merged into.
    /// </summary>
    public bool MergedIntoVisible { get; set; }

    /// <summary>
    /// Gets or sets whether the user may see the ticket this one follows up.
    /// </summary>
    public bool FollowUpOfVisible { get; set; }

    /// <summary>
    /// Gets or sets the ticket this one was merged into.
    /// </summary>
    public ContentItem MergedInto { get; set; }

    /// <summary>
    /// Gets or sets the closed ticket this one follows up.
    /// </summary>
    public ContentItem FollowUpOf { get; set; }
}

/// <summary>
/// The ticket's values the properties panel edits.
/// </summary>
public class TicketPropertiesViewModel
{
    /// <summary>
    /// Gets or sets the categories of the ticket type, for the picker; none when it has no categories.
    /// </summary>
    public List<CrestApps.OrchardCore.ContentFields.Taxonomies.CascadingPickerItem> Categories { get; set; } = [];

    /// <summary>
    /// Gets or sets the ticket's category as names from the top, or <see langword="null"/>.
    /// </summary>
    public string CategoryText { get; set; }

    /// <summary>
    /// Gets or sets what applying the category's routing would change (desk, team, priority), empty when nothing.
    /// </summary>
    public List<string> CategoryRoutingChanges { get; set; } = [];

    /// <summary>
    /// Gets or sets the ticket.
    /// </summary>
    public ContentItem Ticket { get; set; }

    /// <summary>
    /// Gets or sets the ticket's part.
    /// </summary>
    public TicketPart Part { get; set; }

    /// <summary>
    /// Gets or sets the statuses.
    /// </summary>
    public List<SelectListItem> Statuses { get; set; } = [];

    /// <summary>
    /// Gets or sets the priorities.
    /// </summary>
    public List<SelectListItem> Priorities { get; set; } = [];

    /// <summary>
    /// Gets or sets the desks.
    /// </summary>
    public List<SelectListItem> Desks { get; set; } = [];

    /// <summary>
    /// Gets or sets the team's name.
    /// </summary>
    public string TeamName { get; set; }

    /// <summary>
    /// Gets or sets the assignee's name.
    /// </summary>
    public string AssigneeName { get; set; }

    /// <summary>
    /// Gets or sets the name of the channel the ticket came in through, such as Customer portal.
    /// </summary>
    public string ChannelName { get; set; }

    /// <summary>
    /// Gets or sets whether the user may change the status, priority and desk.
    /// </summary>
    public bool CanEdit { get; set; }

    /// <summary>
    /// Gets or sets whether the user may change the team and the assignee.
    /// </summary>
    public bool CanAssign { get; set; }

    /// <summary>
    /// Gets or sets whether the ticket can't change any more.
    /// </summary>
    public bool IsReadOnly { get; set; }
}

/// <summary>
/// The requester panel of the ticket page.
/// </summary>
public class TicketRequesterViewModel
{
    /// <summary>
    /// Gets or sets the ticket's part.
    /// </summary>
    public TicketPart Part { get; set; }

    /// <summary>
    /// Gets or sets the requester's name.
    /// </summary>
    public string RequesterName { get; set; }

    /// <summary>
    /// Gets or sets the requester's other tickets, newest first.
    /// </summary>
    public List<TicketRow> PreviousTickets { get; set; } = [];

    /// <summary>
    /// Gets or sets the number of the requester's other tickets.
    /// </summary>
    public int PreviousTotal { get; set; }

    /// <summary>
    /// Gets or sets the participants' names.
    /// </summary>
    public List<string> Participants { get; set; } = [];
}

/// <summary>
/// The service-level panel of the ticket page.
/// </summary>
public class TicketServiceLevelsViewModel
{
    /// <summary>
    /// Gets or sets the ticket's timers, newest first.
    /// </summary>
    public List<CrestApps.OrchardCore.ServiceLevels.Models.ServiceLevelTimer> Timers { get; set; } = [];

    /// <summary>
    /// Gets or sets the time the page was built.
    /// </summary>
    public DateTime NowUtc { get; set; }
}

/// <summary>
/// The links panel of the ticket page.
/// </summary>
public class TicketLinksViewModel
{
    /// <summary>
    /// Gets or sets the ticket.
    /// </summary>
    public ContentItem Ticket { get; set; }

    /// <summary>
    /// Gets or sets the links with their display names and addresses.
    /// </summary>
    public List<TicketLinkView> Links { get; set; } = [];

    /// <summary>
    /// Gets or sets the tickets that name this one as their problem.
    /// </summary>
    public List<TicketLinkView> Incidents { get; set; } = [];

    /// <summary>
    /// Gets or sets how many of the problem's incidents the user can't see.
    /// </summary>
    public int HiddenIncidents { get; set; }

    /// <summary>
    /// Gets or sets the record kinds a link can point at.
    /// </summary>
    public List<SelectListItem> Kinds { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the user may add links.
    /// </summary>
    public bool CanEdit { get; set; }
}

/// <summary>
/// A link of a ticket, as the links panel shows it.
/// </summary>
public sealed class TicketLinkView
{
    /// <summary>
    /// Gets or sets the link.
    /// </summary>
    public TicketLink Link { get; set; }

    /// <summary>
    /// Gets or sets the linked record's name, or <see langword="null"/> when no module describes records of its kind.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the linked record's kind name.
    /// </summary>
    public string KindName { get; set; }

    /// <summary>
    /// Gets or sets the linked record's admin address, if any.
    /// </summary>
    public string Url { get; set; }
}

/// <summary>
/// What using a reply template on a ticket also changes.
/// </summary>
public class TicketMacroViewModel
{
    /// <summary>
    /// Gets or sets the status the ticket moves to.
    /// </summary>
    public string StatusId { get; set; }

    /// <summary>
    /// Gets or sets the priority the ticket gets.
    /// </summary>
    public string PriorityId { get; set; }

    /// <summary>
    /// Gets or sets the team the ticket goes to.
    /// </summary>
    public string TeamId { get; set; }

    /// <summary>
    /// Gets or sets the statuses.
    /// </summary>
    [BindNever]
    public List<SelectListItem> Statuses { get; set; } = [];

    /// <summary>
    /// Gets or sets the priorities.
    /// </summary>
    [BindNever]
    public List<SelectListItem> Priorities { get; set; } = [];
}

/// <summary>
/// The Tickets tab of an account's page.
/// </summary>
public class AccountTicketsTabViewModel
{
    public string AccountId { get; set; }

    public int Total { get; set; }

    public int Open { get; set; }

    public bool CanCreate { get; set; }

    public IReadOnlyList<AccountTicketRow> Tickets { get; set; } = [];
}

/// <summary>
/// A ticket on an account's Tickets tab.
/// </summary>
public sealed class AccountTicketRow
{
    public string Id { get; set; }

    public string Number { get; set; }

    public string Subject { get; set; }

    public string Status { get; set; }

    public string StatusColor { get; set; }

    public string Priority { get; set; }

    public DateTime? ModifiedUtc { get; set; }
}
