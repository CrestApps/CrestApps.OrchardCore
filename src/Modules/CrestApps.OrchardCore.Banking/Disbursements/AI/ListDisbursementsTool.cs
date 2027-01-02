using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Banking.Disbursements.Core.Services;
using CrestApps.OrchardCore.Banking.Disbursements.Models;
using CrestApps.OrchardCore.Banking.Disbursements.Services;
using CrestApps.OrchardCore.SourceAccess;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.Disbursements.AI;

/// <summary>
/// Lists the money the business sent out or is about to send, with how far each payment is and why one came back.
/// </summary>
internal sealed class ListDisbursementsTool : SignedInAITool
{
    /// <summary>
    /// The name the model calls the tool by.
    /// </summary>
    public const string ToolName = "listDisbursements";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "payee": { "type": "string", "description": "Part of the name of who is paid, or the trace number of the payment." },
            "status": { "type": "string", "enum": ["Pending", "Batched", "Submitted", "Settled", "Returned", "Failed", "Canceled", "Reversed"], "description": "Pending and Batched were not sent yet, Submitted is on its way, Settled arrived, Returned came back from the bank, Reversed was taken back after it arrived." },
            "page": { "type": "integer", "minimum": 1 },
            "pageSize": { "type": "integer", "minimum": 1, "maximum": 50 }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Lists the money the business sends out, newest first, such as net pay, payments to contractors and garnishments: who is paid, how much, how, whether it was sent and arrived, and the bank's reason when it came back. Use it to answer whether a payment went out. It never shows a bank account.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override string Refused => "Nothing was listed";

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        // The access rule read whose payments the caller may see; without it, nothing is shown.
        if (arguments.GetAuthorizedRecord<SourceAccessFilter>() is not { } access)
        {
            return Refuse("it is not known whose payments the user may see.");
        }

        DisbursementStatus? status = null;

        if (AIModuleTools.ReadString(arguments, "status") is { } statusText)
        {
            if (!Enum.TryParse<DisbursementStatus>(statusText, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
            {
                return Refuse($"'{statusText}' is not a status. There are: {string.Join(", ", Enum.GetNames<DisbursementStatus>())}.");
            }

            status = parsed;
        }

        var (page, pageSize) = AIModuleTools.ReadPaging(arguments);
        var (total, disbursements) = await services.GetRequiredService<IDisbursementStore>().ListPageAsync(
            new DisbursementQuery
            {
                Status = status,
                Search = AIModuleTools.ReadString(arguments, "payee"),
                Access = access,
            },
            (page - 1) * pageSize,
            pageSize,
            cancellationToken);
        var localClock = services.GetRequiredService<ILocalClock>();
        var methods = services.GetRequiredService<IDisbursementService>().Providers
            .GroupBy(provider => provider.Method, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().DisplayName.Value, StringComparer.Ordinal);
        var items = new List<object>();

        foreach (var disbursement in disbursements)
        {
            items.Add(new
            {
                payee = disbursement.PayeeName,
                amount = disbursement.Amount,
                currency = disbursement.Currency,
                method = methods.GetValueOrDefault(disbursement.Method ?? string.Empty) ?? disbursement.Method,
                status = disbursement.Status.ToString(),
                source = disbursement.SourceKind,
                memo = disbursement.Memo,
                accountTest = disbursement.IsPrenote ? true : (bool?)null,
                created = await AIModuleTools.ToLocalAsync(localClock, disbursement.CreatedUtc),
                arrives = disbursement.EffectiveDate?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                sent = await AIModuleTools.ToLocalAsync(localClock, disbursement.SubmittedUtc),
                closed = await AIModuleTools.ToLocalAsync(localClock, disbursement.ClosedUtc),
                traceNumber = disbursement.TraceNumber,
                failureCode = disbursement.FailureCode,
                failureReason = disbursement.FailureReason,
            });
        }

        return AIModuleTools.Json(new { total, page, pageSize, disbursements = items });
    }
}
