using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Parts;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Tickets.Models;
using Json.Schema;
using static CrestApps.OrchardCore.Recipes.Core.Schemas.RecordSchemaBuilders;

namespace CrestApps.OrchardCore.Tickets.Recipes;

/// <summary>
/// Describes <see cref="TicketPart"/> to CrestApps Recipes.
/// </summary>
internal sealed class TicketPartSchemaDefinition : PartSchemaDefinitionBase
{
    /// <inheritdoc/>
    public override string Name => nameof(TicketPart);

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildSettingsCore()
        => Record(
            "The settings of the part on a content type.",
            (nameof(TicketPartSettings), Record(
                "The settings of a ticket type: what a new ticket of the type starts with.",
                (nameof(TicketPartSettings.DefaultDeskId), Text("The desk a new ticket of the type goes to when none is given.")),
                (nameof(TicketPartSettings.DefaultTeamId), Text("The team a new ticket goes to, before the desk's.")),
                (nameof(TicketPartSettings.DefaultPriorityId), Text("The priority a new ticket starts with.")),
                (nameof(TicketPartSettings.ServiceLevelPolicyId), Text("The service-level policy of the type, before the desk's.")),
                (nameof(TicketPartSettings.RequiredSkills), ListOf(Record(
                    "A skill the work needs, at a lowest proficiency.",
                    (nameof(SkillRequirement.SkillId), Text("The skill.")),
                    (nameof(SkillRequirement.MinProficiency), WholeNumber("The lowest proficiency, from 1."))), "The skills an assignee needs.")),
                (nameof(TicketPartSettings.CustomerSubmittable), Flag("Whether customers may submit the type from the portal.")),
                (nameof(TicketPartSettings.PortalDescription), Text("What the portal says about the type.")),
                (nameof(TicketPartSettings.CategoryTaxonomyId), Text("The taxonomy the type's tickets take their category from; empty when the type has no categories. The taxonomy's terms may carry a TicketCategoryPart with the routing of their tickets.")),
                (nameof(TicketPartSettings.CategoryRequired), Flag("Whether a ticket of the type needs a category when it is opened from a form (the agents' page, the portal, the web form). Tickets opened through the API, workflows or e-mail may have none.")),
                (nameof(TicketPartSettings.CategoryLeavesOnly), Flag("Whether only a category without sub-categories may be chosen (the most specific one).")))),
            (nameof(TicketApprovalSettings), Record(
                "The approval steps of a ticket type, in the Ticket part's settings on the type.",
                (nameof(TicketApprovalSettings.Steps), ListOf(Record(
                    "One approval step of a ticket type.",
                    (nameof(TicketApprovalStepDefinition.Name), Text("The step's name.")),
                    (nameof(TicketApprovalStepDefinition.ApproverIds), TextList("The users who may decide it.")),
                    (nameof(TicketApprovalStepDefinition.RequesterManager), Flag("Whether the requester's manager (from their staff record) may decide it too."))), "The steps a new ticket of the type waits for, in order; none means no approval.")),
                (nameof(TicketApprovalSettings.WaitingStatusId), Text("The status a ticket waits in, such as \"Waiting for approval\", or null for the first waiting status.")))));

    /// <inheritdoc/>
    protected override JsonSchemaBuilder BuildPartSchemaCore()
        => Record(
            "Makes a content item a ticket. The site keeps the counts, times and service-level values as the ticket is worked.",
            (nameof(TicketPart.Number), Text("The ticket number people quote, such as T-1001.")),
            (nameof(TicketPart.DeskId), Text("The desk the ticket belongs to.")),
            (nameof(TicketPart.StatusId), Text("The ticket's status.")),
            (nameof(TicketPart.StatusCategory), Choice<TicketStatusCategory>("The category of the ticket's status.")),
            (nameof(TicketPart.PriorityId), Text("The ticket's priority.")),
            (nameof(TicketPart.PriorityRank), WholeNumber("The priority's rank when it was set, for sorting by urgency.")),
            (nameof(TicketPart.Requester), Party("Who asked: a user, a customer, a contact or a guest.")),
            (nameof(TicketPart.RequesterContact), Record(
                "How to reach the requester when the ticket was opened.",
                (nameof(ContactInfo.Name), Text("The name, such as a person's full name or a company's name.")),
                (nameof(ContactInfo.Email), Text("The e-mail address.")),
                (nameof(ContactInfo.Phone), Text("The phone number, in E.164 form, so it matches the CRM, the do-not-call lists and caller ID.")),
                (nameof(ContactInfo.Address), PostalAddress("The postal address, or null.")))),
            (nameof(TicketPart.AccountId), Text("The account the ticket is for, a content item id.")),
            (nameof(TicketPart.TeamId), Text("The team that works the ticket.")),
            (nameof(TicketPart.AssigneeId), Text("The user the ticket is assigned to.")),
            (nameof(TicketPart.Channel), Text("Where the ticket came in, such as Email or Portal; empty for the admin.")),
            (nameof(TicketPart.Participants), ListOf(Party("A party."), "The people copied on the ticket and those who follow it.")),
            (nameof(TicketPart.Links), ListOf(Record(
                "A record a ticket is linked to, such as an order, an asset or another ticket.",
                (nameof(TicketLink.Record), Text("The record. Written as Kind:Id.")),
                (nameof(TicketLink.Kind), Text("How they relate, such as Related, Parent, Child or Duplicate."))), "The records the ticket is linked to.")),
            (nameof(TicketPart.MergedIntoId), Text("The ticket this one was merged into.")),
            (nameof(TicketPart.FollowUpOfId), Text("The closed ticket this one follows up.")),
            (nameof(TicketPart.FirstResponseUtc), UtcDateTime("When the first public agent reply was sent, in UTC.", optional: true)),
            (nameof(TicketPart.SolvedUtc), UtcDateTime("When the ticket was last solved, in UTC.", optional: true)),
            (nameof(TicketPart.FirstSolvedUtc), UtcDateTime("When the ticket was first solved, in UTC. Solving it again after it is reopened keeps it.", optional: true)),
            (nameof(TicketPart.ClosedUtc), UtcDateTime("When the ticket was closed, in UTC.", optional: true)),
            (nameof(TicketPart.Satisfaction), Record(
                "The requester's rating, once given.",
                (nameof(TicketSatisfaction.Score), WholeNumber("The score the requester gave.")),
                (nameof(TicketSatisfaction.Comment), Text("What the requester added, if anything.")),
                (nameof(TicketSatisfaction.RatedUtc), UtcDateTime("When they rated it.")))),
            (nameof(TicketPart.RatingRequestedUtc), UtcDateTime("When the requester was asked to rate the ticket, so they are asked once.", optional: true)),
            (nameof(TicketPart.RatingRequestNotSent), Flag("Whether the request to rate the ticket had nowhere to go (no address, or no page to rate it on), so the requester was never asked.")),
            (nameof(TicketPart.RequesterUnverified), Flag("Whether the requester's e-mail address is unconfirmed (a guest typed it): e-mails to it carry only fixed text and the ticket's number, never the subject, name or link the guest's words would fill, so the site can't be used to send someone else's text to any address.")),
            (nameof(TicketPart.AccessVersion), WholeNumber("The version of the ticket's guest and rating links: raising it (on a merge, an erasure) makes every link sent before stop working.")),
            (nameof(TicketPart.Approval), Record(
                "The ticket's approval, when its type asks for one.",
                (nameof(TicketApproval.State), Choice<TicketApprovalState>("Where the approval stands.")),
                (nameof(TicketApproval.Steps), ListOf(Record(
                    "One step of a ticket's approval.",
                    (nameof(TicketApprovalStep.Name), Text("The step's name, such as \"Manager\" or \"Finance\".")),
                    (nameof(TicketApprovalStep.ApproverIds), TextList("The users who may decide the step.")),
                    (nameof(TicketApprovalStep.Decision), Choice<TicketApprovalDecision>("The decision, once made.", optional: true)),
                    (nameof(TicketApprovalStep.DecidedById), Text("Who decided.")),
                    (nameof(TicketApprovalStep.DecidedByName), Text("The name of who decided.")),
                    (nameof(TicketApprovalStep.DecidedUtc), UtcDateTime("When it was decided.", optional: true)),
                    (nameof(TicketApprovalStep.Comment), Text("The approver's comment."))), "The steps, in order.")),
                (nameof(TicketApproval.CurrentStep), WholeNumber("The index of the step waited for while State is Pending.")),
                (nameof(TicketApproval.HeldStatusId), Text("The status the ticket had when it started waiting, which it goes back to once approved.")))),
            (nameof(TicketPart.StatusChangedUtc), UtcDateTime("When the status last changed, in UTC.", optional: true)),
            (nameof(TicketPart.LastCustomerActivityUtc), UtcDateTime("When the requester last wrote, in UTC.", optional: true)),
            (nameof(TicketPart.LastAgentActivityUtc), UtcDateTime("When an agent last replied, in UTC.", optional: true)),
            (nameof(TicketPart.ReplyCount), WholeNumber("How many public replies the ticket has.")),
            (nameof(TicketPart.AgentReplyCount), WholeNumber("How many public replies agents sent themselves (not automated ones).")),
            (nameof(TicketPart.ReopenCount), WholeNumber("How many times the ticket was reopened.")),
            (nameof(TicketPart.ReassignmentCount), WholeNumber("How many times the ticket changed hands.")),
            (nameof(TicketPart.EscalationLevel), WholeNumber("How far the ticket was escalated; 0 when it wasn't.")),
            (nameof(TicketPart.NextDueUtc), UtcDateTime("The earliest due time of the ticket's running service-level timers, in UTC, for lists and views.", optional: true)),
            (nameof(TicketPart.AssignedUtc), UtcDateTime("When the ticket was last given to its assignee, so team assignment can take turns.", optional: true)),
            (nameof(TicketPart.CategoryId), Text("The category: a term of the taxonomy the ticket type names (CategoryTaxonomyId), or none.")),
            (nameof(TicketPart.CategoryPath), Text("The category and the categories above it as ids, top first, written /top/child/category/, so a filter on a category finds its sub-categories too. Kept with CategoryId.")),
            (nameof(TicketPart.SolvedById), Text("The user who last solved the ticket, when a person did.")),
            (nameof(TicketPart.Impact), Choice<TicketLevel>("How much of the business the ticket touches.", optional: true)),
            (nameof(TicketPart.Urgency), Choice<TicketLevel>("How soon it must be dealt with.", optional: true)),
            (nameof(TicketPart.EstimatedStartUtc), UtcDateTime("When work on it is planned to start, in UTC.", optional: true)),
            (nameof(TicketPart.EstimatedMinutes), WholeNumber("How long the work is expected to take, in minutes.", optional: true)),
            (nameof(TicketPart.BillingType), Choice<TicketBillingType>("How the work is charged.", optional: true)),
            (nameof(TicketPart.AgreementId), Text("The agreement with the account the ticket works under, when agreements are on.")));
}
