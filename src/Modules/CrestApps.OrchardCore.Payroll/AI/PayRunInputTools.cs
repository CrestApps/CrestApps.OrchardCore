using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.AI;

internal sealed class CreatePayRunTool : PayRunTool
{
    public const string ToolName = "createPayRun";

    public override string Name => ToolName;

    public override string Description => "Opens a regular or off-cycle pay run. Give a schedule or selected staff. With a schedule, omitted dates default to its current period. Without one, give all three dates.";

    public override JsonElement JsonSchema { get; } = Schema("""
        {
          "type":"object",
          "properties":{
            "employerId":{"type":"string"},
            "scheduleId":{"type":"string"},
            "staffMemberIds":{"type":"array","items":{"type":"string"},"minItems":1},
            "type":{"type":"string","enum":["Regular","OffCycle"]},
            "title":{"type":"string"},
            "periodStart":{"type":"string","format":"date"},
            "periodEnd":{"type":"string","format":"date"},
            "payDate":{"type":"string","format":"date"}
          },
          "required":["employerId","type"],
          "additionalProperties":false
        }
        """);

    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "employerId") is not { } employer
            || !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.PreparePayRuns, employer)
            || await services.GetRequiredService<EmployerStore>().FindByIdAsync(employer, cancellationToken) is null)
        {
            return "No accessible employer matches that id.";
        }

        var type = Read(arguments, "type");

        if (type is not ("Regular" or "OffCycle"))
        {
            return "Nothing was created. Choose Regular or OffCycle.";
        }

        var manager = services.GetRequiredService<IPayRunManager>();
        var run = await manager.NewAsync(cancellationToken: cancellationToken);
        run.EmployerId = employer;
        run.PayScheduleId = Read(arguments, "scheduleId");
        run.Title = PayRunTitles.Trim(Read(arguments, "title"));
        run.Type = type == "Regular" ? PayRunType.Regular : PayRunType.OffCycle;

        if (arguments.TryGetValue("staffMemberIds", out var value))
        {
            var ids = JsonSerializer.SerializeToElement(value);

            if (ids.ValueKind != JsonValueKind.Array || ids.GetArrayLength() == 0
                || ids.EnumerateArray().Any(id => id.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(id.GetString())))
            {
                return "Nothing was created. Give a nonempty list of staff ids.";
            }

            run.StaffMemberIds = [.. ids.EnumerateArray().Select(id => id.GetString().Trim()).Distinct(StringComparer.Ordinal)];
        }

        if (!TryDay(arguments, "periodStart", out var start) || !TryDay(arguments, "periodEnd", out var end) || !TryDay(arguments, "payDate", out var pay))
        {
            return "Nothing was created. Give dates as yyyy-MM-dd.";
        }

        if (run.PayScheduleId is not null)
        {
            var schedule = await services.GetRequiredService<IPayScheduleManager>().FindByIdAsync(run.PayScheduleId, cancellationToken);

            if (schedule is null)
            {
                return "Nothing was created. The pay schedule was not found.";
            }

            var today = await services.GetRequiredService<ILocalClock>().GetLocalNowAsync();
            var period = schedule.PeriodOn(DateOnly.FromDateTime(today.DateTime));
            start ??= period.Start;
            end ??= period.End;
            pay ??= schedule.PayDateFor(end.Value);
        }

        run.PeriodStart = start.GetValueOrDefault();
        run.PeriodEnd = end.GetValueOrDefault();
        run.PayDate = pay.GetValueOrDefault();

        var validation = await manager.ValidateAsync(run, cancellationToken);

        if (!validation.Succeeded)
        {
            return string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
        }

        var result = await services.GetRequiredService<IPayRunService>().OpenAsync(run, user, cancellationToken);

        return result.Succeeded ? JsonSerializer.Serialize(DescribeRun(run), JsonOptions) : Outcome(result);
    }

    internal static bool TryDay(AIFunctionArguments arguments, string name, out DateOnly? day)
    {
        day = null;

        if (Read(arguments, name) is not { } text)
        {
            return true;
        }

        if (!DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
        {
            return false;
        }

        day = parsed;

        return true;
    }
}

internal abstract class PayRunInputTool : PayRunTool
{
    protected sealed override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (Read(arguments, "runId") is not { } id
            || await services.GetRequiredService<IPayRunManager>().FindByIdAsync(id, cancellationToken) is not { } run
            || !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.PreparePayRuns, run.EmployerId))
        {
            return "No accessible pay run matches that id.";
        }

        if (!run.IsOpen)
        {
            return "Nothing was changed. The run no longer accepts inputs.";
        }

        var inputs = services.GetRequiredService<IPayRunInputManager>();
        var remove = this is DeletePayRunInputTool;
        PayRunInput input;

        if (remove)
        {
            if (Read(arguments, "inputId") is not { } inputId
                || await inputs.FindByIdAsync(inputId, cancellationToken) is not { } found || found.RunId != run.ItemId)
            {
                return "Nothing was deleted. No input on the run matches that id.";
            }

            input = found;
        }
        else
        {
            input = await inputs.NewAsync(cancellationToken: cancellationToken);
            input.RunId = run.ItemId;
            input.StaffMemberId = Read(arguments, "staffMemberId");
        }

        if (string.IsNullOrEmpty(input.StaffMemberId)
            || !await services.GetRequiredService<IPayProfileService>().MayChangePayOfAsync(user, input.StaffMemberId, cancellationToken))
        {
            return "You may not change pay for this person.";
        }

        if (remove)
        {
            if (!await inputs.DeleteAsync(input, cancellationToken))
            {
                return "The input could not be deleted.";
            }
        }
        else
        {
            if (!TryNumber(arguments, "hours", out var hours) || !TryNumber(arguments, "rate", out var rate)
                || !TryNumber(arguments, "amount", out var amount) || !CreatePayRunTool.TryDay(arguments, "date", out var date))
            {
                return "Nothing was added. Check the numbers and date.";
            }

            input.PayCodeId = Read(arguments, "payCodeId");
            input.Date = date;
            input.Hours = hours;
            input.Amount = amount;
            input.Rate = rate;
            input.Note = Read(arguments, "note");
            input.Origin = "Payroll assistant";
            var validation = await inputs.ValidateAsync(input, cancellationToken);

            if (!validation.Succeeded)
            {
                return string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
            }

            await inputs.CreateAsync(input, cancellationToken);
        }

        var recalculation = run.Status == PayRunStatus.Draft ? null
            : await services.GetRequiredService<IPayRunService>().CalculateAsync(run, user, [input.StaffMemberId], cancellationToken);

        return JsonSerializer.Serialize(new { changed = true, removed = remove, inputId = input.ItemId, recalculationErrors = recalculation?.Errors }, JsonOptions);
    }

    private static bool TryNumber(AIFunctionArguments arguments, string name, out decimal? number)
    {
        number = null;

        if (Read(arguments, name) is not { } text)
        {
            return true;
        }

        if (!decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var parsed))
        {
            return false;
        }

        number = parsed;

        return true;
    }
}

internal sealed class AddPayRunInputTool : PayRunInputTool
{
    public const string ToolName = "addPayRunInput";
    public override string Name => ToolName;
    public override string Description => "Adds hours, rate or amount on a pay code for one person. A calculated run is recalculated for that person.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"runId":{"type":"string"},"staffMemberId":{"type":"string"},"payCodeId":{"type":"string"},
        "date":{"type":"string","format":"date"},"hours":{"type":"number"},"rate":{"type":"number"},"amount":{"type":"number"},"note":{"type":"string"}},
        "required":["runId","staffMemberId","payCodeId"],"additionalProperties":false}
        """);
}

internal sealed class DeletePayRunInputTool : PayRunInputTool
{
    public const string ToolName = "deletePayRunInput";
    public override string Name => ToolName;
    public override string Description => "Removes one input from an open run. Use its id from getPayRun.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"runId":{"type":"string"},"inputId":{"type":"string"}},"required":["runId","inputId"],"additionalProperties":false}
        """);
}
