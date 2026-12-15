using System.Collections.Frozen;
using System.Text.Json.Nodes;

namespace CrestApps.OrchardCore.AI.Core;

/// <summary>
/// The AI tools that needed only the AI feature before 3.0.0 and now need the Orchard Core AI Agent feature too. A site
/// whose stored configuration names one of them used them, so the upgrade turns on AI Agent for it. The names are written
/// out because this library doesn't use the types of the modules that add the tools; a test checks that each is a
/// registered tool.
/// </summary>
public static class AIAgentUpgradeTools
{
    /// <summary>
    /// Gets the names of the tools.
    /// </summary>
    public static FrozenSet<string> Names { get; } = new[]
    {
        // Agentic Commerce, the storefront tools.
        "searchStoreProducts", "getStoreProduct", "startStoreCheckout", "addToStoreCart", "getStoreCart",

        // Calendars.
        "listCalendars", "findCalendarEvents", "findFreeTime", "createCalendarEvent", "moveCalendarEvent", "cancelCalendarEvent",

        // Dispatch.
        "workOrderCreate", "workOrderStatus", "workOrderSummarize", "dispatchFindTechnician", "dispatchOptimizeAndExplain",
        "dispatchRescheduleVisit", "dispatchWhereIsMyTechnician",

        // Invoicing.
        "findInvoices", "summarizeReceivables", "draftInvoice", "sendInvoiceReminder",

        // Learning AI.
        "getMyLearningProgress", "getMyNextLesson", "listOverdueLearners", "listLearnersExpiringSoon", "explainMyQuizResult",

        // NLWeb.
        "ask",

        // Payroll AI.
        "payrollMyPayStatement", "payrollPayRunChanges",

        // Scheduling.
        "listAppointmentTypes", "findAppointmentSlots", "bookAppointment", "changeAppointment",

        // SEO.
        "getSchemaOrgOptions", "configureContentTypeSchemaOrg", "configureSiteStructuredData",

        // Staff.
        "staffFind", "staffReportingLine",

        // Surveys AI.
        "list_surveys", "get_survey_results", "create_survey_draft",

        // Tickets.
        "listTicketOptions", "searchTickets", "getTicket", "createTicket", "addTicketReply", "updateTicket",

        // Workforce contact center.
        "workforceForecastSummary", "workforceOutOfAdherence",

        // Workforce.
        "workforceWhoIsWorking", "workforceMySchedule", "workforceFindCover", "workforceExplainViolations",
        "workforceTimeOffBalance", "workforceRequestTimeOff",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Whether any of the names is one of the tools.
    /// </summary>
    /// <param name="names">The tool names, such as those a profile selects.</param>
    /// <returns><see langword="true"/> when one of them is one of the tools.</returns>
    public static bool AnyIn(IEnumerable<string> names)
        => names?.Any(name => name is not null && Names.Contains(name)) == true;

    /// <summary>
    /// Whether any text in the stored values is one of the tools' names, wherever it is kept: the tools a profile selects,
    /// its post-session tools, or a settings group's tool list.
    /// </summary>
    /// <param name="node">The stored values.</param>
    /// <returns><see langword="true"/> when a text is one of the tools' names.</returns>
    public static bool AnyIn(JsonNode node)
        => node switch
        {
            JsonValue value => value.TryGetValue<string>(out var text) && Names.Contains(text),
            JsonArray array => array.Any(AnyIn),
            JsonObject entries => entries.Any(entry => AnyIn(entry.Value)),
            _ => false,
        };
}
