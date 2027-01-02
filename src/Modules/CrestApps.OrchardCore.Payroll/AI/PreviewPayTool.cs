using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// Shows what a person would be paid for a period, without keeping anything, as the preview of their pay profile does.
/// </summary>
internal sealed class PreviewPayTool : PayRunAIToolBase
{
    /// <summary>
    /// The name the model calls the tool by.
    /// </summary>
    public const string ToolName = "previewPay";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "person": { "type": "string", "description": "The person's full name or employee number." },
            "employer": { "type": "string", "description": "The employer's name, for someone two employers pay." },
            "on": { "type": "string", "format": "date", "description": "A day of the pay period to work out, as yyyy-MM-dd. Leave out for the period of today." }
          },
          "required": ["person"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc/>
    public override string Name => ToolName;

    /// <inheritdoc/>
    public override string Description => "Works out what one person would be paid for a pay period as things are now, and keeps nothing: each earning, deduction and tax, gross and net pay, how net pay would be split, and what to look at. It does not know what was added to a pay run, such as a bonus; for a period that has a run, getPayStatement shows the pay in it.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "person") is not { } text)
        {
            return "Say who: give the person's full name or employee number.";
        }

        if (!TryReadDay(arguments, "on", out var day))
        {
            return "Give the day as yyyy-MM-dd.";
        }

        var (person, error) = await FindViewedPersonAsync(text, arguments, services, user, cancellationToken);

        if (error is not null)
        {
            return error;
        }

        if (await services.GetRequiredService<PayPreviewService>().PreviewAsync(person.Profile, day, cancellationToken) is not { } preview)
        {
            return $"There is nothing to work out: {person.Name} is on no pay schedule. It is chosen on their pay profile.";
        }

        return JsonSerializer.Serialize(new
        {
            person = person.Name,
            employer = preview.Employer?.Name,
            schedule = preview.Schedule?.Name,
            periodStart = Day(preview.PeriodStart),
            periodEnd = Day(preview.PeriodEnd),
            payDate = Day(preview.PayDate),
            currency = preview.Currency,
            gross = preview.Gross,
            net = preview.Round(preview.Net),
            lines = PayStatementAnswers.Lines(preview.Lines, preview.Codes),
            payments = preview.Payments.Select(payment => new { method = PayStatementAnswers.Method(payment.Method), amount = payment.Amount }),
            warnings = preview.Warnings,
        }, JsonOptions);
    }
}
