using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Adds hours or an amount for one person to one pay run, such as a bonus, as the form on the pay run's page does.
/// </summary>
internal sealed class AddPayRunInputTool : PayRunAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string ToolName = "addPayRunInput";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "run": { "type": "string", "description": "The pay run's number, such as 12." },
            "person": { "type": "string", "description": "The person's full name or employee number." },
            "payCode": { "type": "string", "description": "The code or the name of the pay code, such as a bonus." },
            "hours": { "type": "number", "description": "The hours, for a pay code paid by the hour." },
            "rate": { "type": "number", "description": "The hourly rate, only when it differs from the person's own." },
            "amount": { "type": "number", "description": "The amount, in the employer's currency." },
            "takeHome": { "type": "boolean", "description": "True when the amount is what the person takes home, so the gross is worked out from it." },
            "date": { "type": "string", "format": "date", "description": "The day it was earned, as yyyy-MM-dd, when it matters." },
            "earnedFrom": { "type": "string", "format": "date", "description": "With earnedTo: the earlier weeks a late payment was earned in, as yyyy-MM-dd." },
            "earnedTo": { "type": "string", "format": "date" },
            "note": { "type": "string", "description": "Why, in a few words." }
          },
          "required": ["run", "person", "payCode"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Adds hours or an amount for one person to an open pay run, such as a bonus, a reimbursement or a one-time deduction. It is for this run only. Hours from time sheets are already read when the run is calculated, so never add those. A run that was already calculated is calculated again for the person, and needs approval again when it had it.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (await FindRunAsync(arguments, services, cancellationToken) is not { } run)
        {
            return "Nothing was added: there is no such pay run. Use listPayRuns to find its number.";
        }

        if (!TryReadNumber(arguments, "hours", out var hours) || !TryReadNumber(arguments, "rate", out var rate) || !TryReadNumber(arguments, "amount", out var amount))
        {
            return "Nothing was added: hours, the rate and the amount are numbers, with a dot for decimals.";
        }

        if (!TryReadDay(arguments, "date", out var date) || !TryReadDay(arguments, "earnedFrom", out var earnedFrom) || !TryReadDay(arguments, "earnedTo", out var earnedTo))
        {
            return "Nothing was added: give the days as yyyy-MM-dd.";
        }

        if (!TryReadFlag(arguments, "takeHome", out var takeHome))
        {
            return "Nothing was added: takeHome is true or false.";
        }

        var (person, error) = await FindPersonAsync(Read(arguments, "person"), run.EmployerId, services, cancellationToken);

        if (error is not null)
        {
            return $"Nothing was added. {error}";
        }

        var codes = (await services.GetRequiredService<PayrollAIRecords>().ListCodesAsync(cancellationToken)).Values;

        if (Read(arguments, "payCode") is not { } codeText || PayrollAIRecords.FindCode(codes, codeText) is not { } code)
        {
            return $"Nothing was added: say which pay code. There are: {string.Join(", ", codes.Where(item => item.Enabled).OrderBy(item => item.Code, StringComparer.Ordinal).Select(item => $"{item.Code} ({item.Name})"))}.";
        }

        var inputs = services.GetRequiredService<IPayRunInputManager>();
        var input = await inputs.NewAsync(cancellationToken: cancellationToken);

        input.StaffMemberId = person.Profile.StaffMemberId;
        input.PayCodeId = code.ItemId;
        input.Date = date;
        input.Hours = hours;
        input.Rate = rate;
        input.Amount = amount;
        input.IsNet = takeHome == true;
        input.EarnedFrom = earnedFrom;
        input.EarnedTo = earnedTo;
        input.Note = Read(arguments, "note");
        input.Origin = services.GetRequiredService<IStringLocalizer<AddPayRunInputTool>>()["Added through the AI assistant"];

        if ((await inputs.ListByRunAsync(run.ItemId, cancellationToken)).Any(other => IsSame(other, input)))
        {
            return $"Nothing was added: {person.Name} already has the same {code.Name} in pay run {run.Number}. If they should get it twice, add it with a note that says why.";
        }

        var wasCalculated = run.Status != PayRunStatus.Draft;
        var result = await services.GetRequiredService<PayRunInputService>().AddAsync(run, input, user, cancellationToken);

        if (result.Error is { } refused)
        {
            return $"Nothing was added: {refused}";
        }

        return JsonSerializer.Serialize(new
        {
            result = result.NeedsCalculation
                ? "Added, and the run could not be calculated again, for the reasons in warnings. It can't be paid before it is."
                : wasCalculated
                ? "Added, and calculated again for the person. The run needs approval again if it had it."
                : "Added. The run is not calculated yet.",
            run = run.Number,
            input = input.ItemId,
            person = person.Name,
            payCode = code.Code,
            name = code.Name,
            hours,
            rate,
            amount,
            takeHome = input.IsNet,
            warnings = result.Warnings,
        }, JsonOptions);
    }

    // What someone repeats by mistake: the same pay for the same reason.
    private static bool IsSame(PayRunInput first, PayRunInput second)
        => first.StaffMemberId == second.StaffMemberId
            && first.PayCodeId == second.PayCodeId
            && first.Hours == second.Hours
            && first.Rate == second.Rate
            && first.Amount == second.Amount
            && first.Date == second.Date
            && first.EarnedFrom == second.EarnedFrom
            && first.EarnedTo == second.EarnedTo
            && first.IsNet == second.IsNet
            && (string.IsNullOrEmpty(second.Note) || string.Equals(first.Note, second.Note, StringComparison.OrdinalIgnoreCase));
}
