using System.Text.Json.Nodes;
using CrestApps.OrchardCore.ReferenceCompany;
using CrestApps.OrchardCore.Testing.Simulation;

namespace CrestApps.OrchardCore.OfficeEvaluation.State;

/// <summary>
/// Which stored documents the areas of the company's state show, and where.
/// </summary>
internal static class StateCoverage
{
    /// <summary>
    /// What the name of an area with documents as they are stored starts with.
    /// </summary>
    public const string DocumentsPrefix = "documents/";

    // What every change of a record leaves behind, and what only says when or how often it was changed.
    private static readonly HashSet<string> _bookkeeping = new(
    [
        "AccessVersion", "BookingVersion", "ContentHash", "ContentItemVersionId", "History", "Id", "LastActivityUtc", "ModifiedBy", "ModifiedUtc", "PublishedUtc", "SecurityStamp", "Sequence", "UpdatedUtc", "Version",
    ], StringComparer.Ordinal);

    private static readonly Dictionary<string, ShownDocument[]> _documents = new(StringComparer.Ordinal)
    {
        ["User"] = [Record("users", "UserId", ("RoleNames", "Roles"), ("NormalizedEmail", "Email"))],
        ["RolesDocument"] = [new("roles", _ => "RolesDocument", ToNames([("Roles", "Permissions")]))],
        ["Team"] = [Record("teams")],
        ["StaffMember"] =
        [
            Record("staff", "ItemId", ("TeamMemberships", "Teams"), ("PrimaryTeamId", "Teams")),
            Record("pay", "ItemId", ("Properties", "Basis Rates Salaries")),
        ],
        ["Customer"] = [Record("customers", "ItemId", ("FirstName", "Name"), ("LastName", "Name"), ("CompanyName", "Name"))],
        ["StockItem"] = [Record("stock")],
        ["PurchaseOrder"] = [Record("purchaseOrders")],
        ["Order"] = [Record("orders", "ItemId", ("DiscountTotal", "Discount"), ("Discounts", "Discount"), ("Tenders", "Tendered"), ("RefundStatus", "RefundedAmount"), ("CancelNote", "CancelReason"), ("CanceledUtc", "Status"), ("ItemCount", "Lines"), ("TaxAmount", "Total"), ("IsPaymentCollected", "Tendered"))],
        ["OrderReturn"] = [Record("orderReturns", "ItemId", ("ApprovedUtc", "Status"), ("ReceivedUtc", "Status"))],
        ["GiftCard"] = [Record("giftCards", "ItemId", ("Activity", "Balance"))],
        ["Coupon"] = [Record("coupons")],
        ["Invoice"] =
        [
            Record("invoices", "ItemId", ("Totals", "Subtotal TaxTotal Total"), ("Taxes", "TaxTotal"), ("Schedule", "Parts"), ("BillTo", "BillTo Name Email"), ("Approval", "SubmittedBy ApprovedBy"), ("IssuedUtc", "Status"), ("VoidedUtc", "Status"), ("Number", "Status"), ("ArchiveFile", "Status"), ("PaymentTermId", "PaymentTermName"), ("TransactionId", "Status")),
        ],
        ["CreditNote"] = [Record("creditNotes", "ItemId", ("Totals", "Total"), ("IssuedUtc", "Status"))],
        ["RecurringPlan"] = [Record("recurringPlans", "ItemId", ("Totals", "Total"), ("Taxes", "Total"), ("RunCount", "Runs"))],
        ["Agreement"] = [Record("agreements", "ItemId", ("Additions", "Lines"))],
        ["Transaction"] = [Record("transactions", "ItemId", ("AmountRefunded", "AmountPaid"), ("SettledUtc", "Status"), ("SettlementMethod", "Status"), ("SettlementReference", "Status"), ("Amount", "TotalAmount"), ("TaxAmount", "TotalAmount"), ("TaxLines", "TotalAmount"), ("AmountAdjusted", "TotalAmount"), ("Events", "Status AmountPaid TotalAmount DueUtc RemindersPaused"))],
        ["StoreCreditAccount"] = [Record("accountMoney", "PartyId", ("Balance", "CreditUsd CreditCad"), ("Activity", "CreditUsd CreditCad"))],
        ["PartyCollectionSettings"] = [new("accountMoney", document => document["Party"]?["Id"]?.GetValue<string>(), ToNames([]))],
        ["Timesheet"] = [Record("timesheets", "ItemId", ("ExportBatchIds", "IsPaid"), ("TotalHours", "Lines"), ("WorkedMinutes", "Lines"), ("CalculatedUtc", "Lines"), ("Attestation", "Status"), ("SubmittedUtc", "Status"), ("DecidedUtc", "Status"), ("LockedUtc", "Status"), ("IsEditable", "Status"))],
        ["TimeOffRequest"] = [Record("timeOff", "ItemId", ("IsOpen", "Status"), ("DecidedUtc", "Status"), ("CalendarEventId", "Status"), ("Days", "Amount"))],
        ["QuantityLedgerEntry"] = [PartOf("timeOffLedger", "AccountId", "Entries")],
        ["EmployeePayProfile"] = [Record("payProfiles", "ItemId", ("TaxId", "TaxIdHint"), ("TaxIdHash", "TaxIdHint"))],
        ["EmployeePayItem"] = [Record("payItems", "ItemId", ("PayCodeId", "Code"))],
        ["GarnishmentOrder"] = [Record("garnishments")],
        ["BankAccount"] = [Record("bankAccounts", "ItemId", ("StatusChangedUtc", "Status"), ("VerifiedUtc", "Status"))],
        ["PayRun"] = [Record("payRuns", "ItemId", ("Totals", "Gross Net CashNeeded"), ("IsOpen", "Status"), ("ApprovalRequestId", "Status"), ("ApprovedUtc", "Status"), ("CalculatedUtc", "Status Statements"), ("PreparedById", "PreparedBy"), ("ProcessedById", "ProcessedBy"), ("ProcessedUtc", "Status"))],
        ["PayRunInput"] = [PartOf("payRuns", "RunId", "Inputs")],
        ["PayStatement"] = [PartOf("payRuns", "RunId", "Statements")],
        ["SchedulingResource"] = [Record("technicians")],
        ["Appointment"] = [Record("visits")],
        ["TicketDesk"] = [Record("ticketDesks")],
        ["TimelineEntry"] = [new("tickets", GetTicketId, ToNames([]), As: "Entries")],
        ["ServiceLevelTimer"] = [new("tickets", GetTicketId, ToNames([]), As: "Targets")],
        ["OmnichannelActivity"] = [Record("activities", "ItemId", ("UrgencyLevel", "Urgency"), ("DispositionId", "Outcome"), ("DispositionedBy", "Outcome"), ("AssignedToUsername", "AssignedToId"), ("AssignedToUtc", "AssignedToId"), ("AssignmentStatus", "AssignedToId Status"), ("CompletedByUsername", "CompletedById"))],
        ["ContactAddressOptOut"] = [Record("optedOutAddresses", "Address")],
        ["LocalDncEntry"] = [Record("optedOutAddresses", "PhoneNumber")],
        ["Enrollment"] = [Record("enrollments", "ItemId", ("Grants", "Sources"), ("IsOpen", "Status"), ("Completion", "Status CompletedUtc"))],
        ["LearningRequirement"] = [Record("learningRequirements")],
        ["RequiredLearningAssignment"] = [Record("requiredLearning", "ItemId", ("IsOpen", "State"))],
        ["CertificationRecord"] = [Record("certificates")],
        ["ContentItem/Account"] = [Content("accounts", ("DisplayText", "Name"), ("TitlePart", "Name"), ("AccountTeamPart.OwnerStaffId", "Owner"), ("AccountTeamPart.TeamStaffIds", "Team"), ("AccountMembersPart", "Members"), ("AccountLocationsPart", "Locations"))],
        ["ContentItem/Contact"] = [Content("contacts", ("DisplayText", "Name"), ("TitlePart", "Name"), ("ContainedPart", "Account"), ("Contact", "Details"), ("OmnichannelContactPart", "Consent"), ("ContactMethods", "Methods"))],
        ["ContentItem/Lead"] = [Content("leads", ("TitlePart", "DisplayText"), ("Lead", "Details"), ("LeadPart.StatusId", "Status"), ("LeadPart", "Part"), ("OmnichannelContactPart", "Consent"), ("ContactMethods", "Methods"))],
        ["ContentItem/SalesOpportunity"] = [Content("opportunities", ("TitlePart", "DisplayText"), ("ContainedPart", "Account"), ("OpportunityPart.StageId", "Stage"), ("OpportunityPart.IsClosed", "Stage"), ("OpportunityPart.IsWon", "Stage"), ("OpportunityPart", "Part"))],
        ["ContentItem/Product"] = [Content("products", ("DisplayText", "Title"), ("TitlePart", "Title"), ("Product", "Details"), ("HtmlBodyPart", "Description"))],
        ["ContentItem/Course"] = [Content("courses", ("TitlePart", "DisplayText"), ("CoursePart", "Course"), ("CourseOutlinePart", "Outline"))],
        ["ContentItem/KnowledgeArticle"] = [Content("articles", ("TitlePart", "DisplayText"), ("MarkdownBodyPart", "Body"), ("RolePickerPart", "Readers"), ("KnowledgeArticle", "Categories"))],
        ["ContentItem/Ticket"] =
        [
            Content("tickets", ("TitlePart", "DisplayText"), ("TicketPart.DeskId", "Desk"), ("TicketPart.StatusId", "Status"), ("TicketPart.StatusCategory", "Status"), ("TicketPart.StatusChangedUtc", "Status"), ("TicketPart.SolvedById", "Status"), ("TicketPart.SolvedUtc", "Status"), ("TicketPart.FirstSolvedUtc", "Status"), ("TicketPart.ClosedUtc", "Status"), ("TicketPart.ReopenCount", "Status"), ("TicketPart.PriorityId", "Priority"), ("TicketPart.PriorityRank", "Priority"), ("TicketPart.AssignedUtc", "AssigneeId"), ("TicketPart.ReassignmentCount", "AssigneeId TeamId"), ("TicketPart.RequesterContact", "RequesterName RequesterEmail"), ("TicketPart.MergedIntoId", "MergedInto"), ("TicketPart.NextDueUtc", "Targets"), ("TicketPart.ReplyCount", "Entries"), ("TicketPart.AgentReplyCount", "Entries"), ("TicketPart.FirstResponseUtc", "Entries"), ("TicketPart.LastAgentActivityUtc", "Entries Status AssigneeId"), ("TicketPart.LastCustomerActivityUtc", "Entries")),
        ],
    };

    /// <summary>
    /// Gets the areas that show the documents of an area of documents.
    /// </summary>
    public static IReadOnlyList<ShownDocument> GetShown(string documentsArea)
        => documentsArea.StartsWith(DocumentsPrefix, StringComparison.Ordinal) ? _documents.GetValueOrDefault(documentsArea.Substring(DocumentsPrefix.Length)) ?? [] : [];

    /// <summary>
    /// Finds the areas whose documents are not known here, so that a change in them would be reported twice.
    /// </summary>
    public static IReadOnlyList<string> FindUnknownAreas(CompanyState state)
    {
        var known = _documents.Values.SelectMany(shown => shown).Select(shown => shown.Area).ToHashSet(StringComparer.Ordinal);

        return [.. state.Areas.Where(area => !area.StartsWith(DocumentsPrefix, StringComparison.Ordinal) && !IsSent(area) && !known.Contains(area))];
    }

    /// <summary>
    /// Gives the fields of a document the names an area has for them, for those that are the same fact there.
    /// </summary>
    /// <param name="shown">How the area shows the document.</param>
    /// <param name="document">The document, or <see langword="null"/>.</param>
    /// <param name="states">States of the company that tell which fields are the same: a name that is put together from a first and a last name is not.</param>
    /// <returns>The facts.</returns>
    public static JsonObject Rename(ShownDocument shown, JsonObject document, params CompanyState[] states)
    {
        if (document is null)
        {
            return null;
        }

        var facts = new JsonObject();

        // A field with the name of the fact wins over another one that is shown as it.
        foreach (var (field, value) in document.OrderByDescending(property => shown.GetNames(property.Key).Contains(property.Key)))
        {
            if (shown.GetNames(field) is [var name] && !states.Any(state => IsAnotherFact(shown, field, name, state)))
            {
                facts.TryAdd(name, value?.DeepClone());
            }
        }

        return facts;
    }

    /// <summary>
    /// Gets the facts of an area that its stored documents have too, so that they are known at any moment of a run.
    /// </summary>
    public static IReadOnlySet<string> GetDocumentNames(string area, CompanyState state)
        => GetDocumentAreas(area, state)
            .SelectMany(documents => documents == area ? state[documents].Values : GetShown(documents).Where(shown => shown.Area == area && shown.As is null).SelectMany(shown => state[documents].Values.Select(document => Rename(shown, document, state))))
            .SelectMany(facts => facts)
            .Select(fact => fact.Key)
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Whether the site has a document of an area, so that its names can be looked up.
    /// </summary>
    public static bool HasDocuments(string area, CompanyState state)
        => GetDocumentAreas(area, state).Any(documents => state[documents].Count > 0);

    /// <summary>
    /// Whether a field of a document says something about the record, and not only about the work on it.
    /// </summary>
    public static bool IsFact(string field)
        => !_bookkeeping.Contains(field);

    /// <summary>
    /// Whether an area has what the site sent, which no document shows.
    /// </summary>
    public static bool IsSent(string area)
        => area is "emails" or "texts" or "notifications" or "requests";

    /// <summary>
    /// Gets the facts that a message the site sent has, by its area.
    /// </summary>
    public static IReadOnlySet<string> GetSentNames(string area)
        => (area switch
        {
            "emails" => typeof(RecordedEmail),
            "texts" => typeof(RecordedText),
            "notifications" => typeof(RecordedNotification),
            "requests" => typeof(RecordedRequest),
            _ => throw new ArgumentException($"The area '{area}' has no messages.", nameof(area)),
        }).GetProperties().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);

    private static IEnumerable<string> GetDocumentAreas(string area, CompanyState state)
        => state.Areas.Where(documents => documents.StartsWith(DocumentsPrefix, StringComparison.Ordinal) && (documents == area || GetShown(documents).Any(shown => shown.Area == area && shown.As is null)));

    // Some record has the fact, and its document doesn't have the same in the field.
    private static bool IsAnotherFact(ShownDocument shown, string field, string name, CompanyState state)
    {
        var documents = state.Areas
            .Where(area => GetShown(area).Contains(shown))
            .SelectMany(area => state[area].Values)
            .Where(document => shown.GetKey(document) is not null)
            .GroupBy(shown.GetKey, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First()[field], StringComparer.Ordinal);

        return state[shown.Area].Any(record => record.Value.ContainsKey(name) && documents.TryGetValue(state.GetSourceId(shown.Area, record.Key) ?? record.Key, out var value) && !JsonNode.DeepEquals(value, record.Value[name]));
    }

    private static ShownDocument Content(string area, params (string Field, string Facts)[] names)
        => Record(area, "ContentItemId", names);

    private static ShownDocument Record(string area, string key = "ItemId", params (string Field, string Facts)[] names)
        => new(area, document => document[key]?.GetValue<string>(), ToNames(names));

    private static ShownDocument PartOf(string area, string key, string fact)
        => new(area, document => document[key]?.GetValue<string>(), ToNames([]), fact);

    private static Dictionary<string, string[]> ToNames((string Field, string Facts)[] names)
        => names.ToDictionary(entry => entry.Field, entry => entry.Facts.Split(' '), StringComparer.Ordinal);

    private static string GetTicketId(JsonObject document)
        => document["Subject"]?.GetValue<string>() is { } subject && subject.StartsWith("Ticket:", StringComparison.Ordinal) ? subject.Substring("Ticket:".Length) : null;
}
