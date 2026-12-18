using OrchardCore.Security.Permissions;
using System.Globalization;
using System.Security.Claims;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Expenses.Core.AI;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Expenses.AI.Suggestions;

/// <summary>
/// Receipt extraction: an expense's merchant, date, total and tax read from a receipt's text, for a report the user may
/// change. Accepting it opens the report with the expense editor filled in; the person picks the category, checks the
/// fields and saves it.
/// </summary>
public sealed class ReceiptExtractionKind : AISuggestionKindBase
{
    /// <summary>The kind's name.</summary>
    public const string KindName = "ReceiptExtraction";

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<ReceiptExtractionKind>("Expense from a receipt");
    private static readonly LocalizationSource _inputLabel = LocalizationSource.Create<ReceiptExtractionKind>("The receipt's text");

    private readonly IExpenseReportService _reports;
    private readonly IExpenseAccessService _access;
    private readonly IAISuggestionService _suggestions;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ReceiptExtractionKind"/> class.
    /// </summary>
    public ReceiptExtractionKind(IExpenseReportService reports, IExpenseAccessService access, IAISuggestionService suggestions, IStringLocalizer<ReceiptExtractionKind> stringLocalizer)
    {
        _reports = reports;
        _access = access;
        _suggestions = suggestions;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override string Name => KindName;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource DisplayName => _displayName;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource InputLabel => _inputLabel;

    /// <inheritdoc/>
    public override string SubjectKind => ExpensesConstants.RecordKinds.ExpenseReport;

    /// <inheritdoc/>
    public override string ToolDescription => "Reads an expense's merchant, date, total and tax from a receipt's text, for a draft or rejected expense report (id). Nothing is saved until the user confirms the expense.";

    /// <inheritdoc/>
    public override string ToolParameters
        => """
            "receiptText": { "type": "string", "description": "The receipt's text." }
            """;

    /// <inheritdoc/>
    public override Permission ToolPermission => ExpensesPermissions.SubmitExpenses;

    /// <inheritdoc/>
    public override async Task<bool> CanSuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return await FindEditableAsync(context.SubjectId, context.User, true, cancellationToken) is not null;
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionResult> SuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await FindEditableAsync(context.SubjectId, context.User, context.CheckAccess, cancellationToken) is null)
        {
            return AISuggestionResult.Fail(S["The expense report doesn't exist, or you may not change it."]);
        }

        var text = context.Values.TryGetValue("input", out var input) && !string.IsNullOrWhiteSpace(input)
            ? input
            : context.Values.TryGetValue("receiptText", out var receiptText) ? receiptText : null;

        if (string.IsNullOrWhiteSpace(text))
        {
            return AISuggestionResult.Fail(S["Paste the receipt's text first."]);
        }

        return await _suggestions.SuggestAsync(new AISuggestionRequest
        {
            Kind = KindName,
            Subject = new RecordRef(ExpensesConstants.RecordKinds.ExpenseReport, context.SubjectId),
            UserId = context.User.FindFirstValue(ClaimTypes.NameIdentifier),
            TemplateId = ReceiptComposer.Template,
            Input = ReceiptComposer.Input(text),
            Read = answer => ReceiptComposer.Read(answer, S["No total could be read from this receipt."]),
        }, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionApplyResult> AcceptAsync(AISuggestion suggestion, ClaimsPrincipal user, string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        if (await FindEditableAsync(suggestion.Subject.Id, user, checkAccess: true, cancellationToken) is null)
        {
            return AISuggestionApplyResult.Fail(S["The expense report doesn't exist, or you may not change it."]);
        }

        // The report opens with the expense editor filled in from the suggestion; the person saves it.
        var route = GetSubjectRoute(suggestion.Subject);
        route["aiReceipt"] = suggestion.ItemId;

        return new AISuggestionApplyResult { Route = route };
    }

    /// <inheritdoc/>
    public override IDictionary<string, object> GetSubjectRoute(RecordRef subject)
        => new Dictionary<string, object>
        {
            ["area"] = ExpensesConstants.Features.Expenses,
            ["controller"] = "ExpenseReports",
            ["action"] = "Report",
            ["id"] = subject.Id,
        };

    /// <summary>
    /// The expense item an accepted suggestion fills the editor with.
    /// </summary>
    /// <param name="suggestion">The suggestion.</param>
    /// <returns>The date, merchant, amount and currency, or <see langword="null"/>.</returns>
    public static (DateOnly? Date, string Merchant, decimal Amount, string Currency)? Fields(AISuggestion suggestion)
    {
        var result = suggestion?.Result;

        if (result?["total"] is not System.Text.Json.Nodes.JsonObject total
            || !decimal.TryParse(AISuggestionGuards.String(total, "amount"), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
        {
            return null;
        }

        DateOnly? date = DateOnly.TryParseExact(AISuggestionGuards.String(result, "date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

        return (date, AISuggestionGuards.String(result, "merchant"), amount, AISuggestionGuards.String(total, "currency"));
    }

    // Without the access check (an AI tool's), any report that can still change: a draft or a rejected one. Accepting
    // the suggestion on its page always checks that the user may change the report.
    private async Task<Models.ExpenseReport> FindEditableAsync(string reportId, ClaimsPrincipal user, bool checkAccess, CancellationToken cancellationToken)
        => !string.IsNullOrEmpty(reportId)
            && user?.Identity?.IsAuthenticated == true
            && await _reports.FindAsync(reportId, cancellationToken) is { } report
            && (checkAccess
                ? await _access.CanEditAsync(user, report, cancellationToken)
                : report.Status is Models.ExpenseReportStatus.Draft or Models.ExpenseReportStatus.Rejected)
                ? report
                : null;
}
