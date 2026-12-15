using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Agents;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Payroll.AI;

internal abstract class PayrollFilingTool : PayrollAIToolBase
{
    protected sealed override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var employerId = Read(arguments, "employerId");

        if (employerId is null && EmployerIsOptional)
        {
            var scope = await services.GetRequiredService<IPayrollScopeService>().GetScopeAsync(user, PayrollPermissions.ManagePayrollFilings, cancellationToken);
            var employers = (await services.GetRequiredService<EmployerStore>().ListAsync(cancellationToken)).Where(item => scope.Allows(item.ItemId)).ToList();

            if (employers.Count == 0)
            {
                return "There is no employer whose filings you may manage. An employer is set up on the payroll pages.";
            }

            if (employers.Count > 1)
            {
                return JsonSerializer.Serialize(new { message = "Choose an employer, and call again with its employerId.", employers = employers.Select(item => new { employerId = item.ItemId, item.Name }) }, JsonOptions);
            }

            employerId = employers[0].ItemId;
        }

        if (employerId is null || !await services.GetRequiredService<IPayrollScopeService>().AuthorizeAsync(user, PayrollPermissions.ManagePayrollFilings, employerId)
            || await services.GetRequiredService<EmployerStore>().FindByIdAsync(employerId, cancellationToken) is not { } employer)
        {
            return "No accessible employer matches that id.";
        }

        return await ExecuteAsync(employer, user, arguments, services, cancellationToken);
    }

    /// <summary>
    /// Gets whether the tool may be called with no employer: it then uses the only employer the caller may manage, or
    /// lists them to choose from. Only for the tools that change nothing.
    /// </summary>
    protected virtual bool EmployerIsOptional => false;

    protected abstract Task<object> ExecuteAsync(Employer employer, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken);

    protected static object Summary(PayrollFiling filing)
        => new { id = filing.ItemId, filing.Form, filing.Year, filing.Quarter, status = filing.Status.ToString(), filing.FiledOn, filing.AmendsId };

    /// <summary>
    /// Gets today's date in the caller's or the site's time zone.
    /// </summary>
    protected static async Task<DateOnly> TodayAsync(IServiceProvider services)
        => DateOnly.FromDateTime((await services.GetRequiredService<ILocalClock>().GetLocalNowAsync()).DateTime);

    protected static string Result(PayrollFilingResult result)
        => JsonSerializer.Serialize(new { result.Succeeded, result.Errors, filing = result.Filing is null ? null : Summary(result.Filing) }, JsonOptions);
}

internal sealed class ListPayrollFilingsTool : PayrollFilingTool
{
    public const string ToolName = "listPayrollFilings";
    public override string Name => ToolName;
    public override string Description => "Lists an employer's payroll filings with their form, quarter and status, optionally filtered by form and year. Without an employerId it uses the only employer, or returns the employers to choose from.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"employerId":{"type":"string","description":"Optional. Leave it out to use the only employer, or to list the employers."},"year":{"type":"integer"},"form":{"type":"string"}},"required":[],"additionalProperties":false}
        """);

    protected override bool EmployerIsOptional => true;

    protected override async Task<object> ExecuteAsync(Employer employer, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var form = Read(arguments, "form");
        var year = Read(arguments, "year");
        var filings = await services.GetRequiredService<IPayrollFilingManager>().ListByEmployersAsync([employer.ItemId], cancellationToken);

        return JsonSerializer.Serialize(new
        {
            today = await TodayAsync(services),
            employer = employer.Name,
            employerId = employer.ItemId,
            filings = filings.Where(item => item.EmployerId == employer.ItemId
                    && (form is null || string.Equals(item.Form, form, StringComparison.OrdinalIgnoreCase))
                    && (year is null || item.Year.ToString(CultureInfo.InvariantCulture) == year))
                .OrderByDescending(item => item.Year).ThenByDescending(item => item.Quarter).Select(Summary),
        }, JsonOptions);
    }
}

internal sealed class GetPayrollFilingTool : PayrollFilingTool
{
    public const string ToolName = "getPayrollFiling";
    public override string Name => ToolName;
    public override string Description => "Reads filing figures, checks and people without tax identifiers or home addresses.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"employerId":{"type":"string"},"filingId":{"type":"string"}},"required":["employerId","filingId"],"additionalProperties":false}
        """);

    protected override async Task<object> ExecuteAsync(Employer employer, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var filings = services.GetRequiredService<IPayrollFilingManager>();

        if (Read(arguments, "filingId") is not { } id || await filings.FindByIdAsync(id, cancellationToken) is not { } filing || filing.EmployerId != employer.ItemId)
        {
            return "No filing matches that id for this employer.";
        }

        return JsonSerializer.Serialize(new
        {
            filing = Summary(filing),
            filing.Boxes,
            filing.Notes,
            people = filing.People.Select(person => new { person.StaffMemberId, person.Name, person.Jurisdiction, person.Boxes }),
        }, JsonOptions);
    }
}

internal sealed class GetPayrollYearEndTool : PayrollFilingTool
{
    public const string ToolName = "getPayrollYearEnd";
    public override string Name => ToolName;
    public override string Description => "Checks whether a payroll year is closed and what blocks closing it.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"employerId":{"type":"string"},"year":{"type":"integer"}},"required":["employerId","year"],"additionalProperties":false}
        """);

    protected override async Task<object> ExecuteAsync(Employer employer, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!int.TryParse(Read(arguments, "year"), out var year) || year is < 1 or > 9998)
        {
            return "Give a valid payroll year.";
        }

        var blockers = await services.GetRequiredService<IPayrollFilingService>().YearEndBlockersAsync(employer, year, cancellationToken);

        return JsonSerializer.Serialize(new { year, closed = employer.ClosedYears.Contains(year), blockers }, JsonOptions);
    }
}

internal sealed class ClosePayrollYearTool : PayrollFilingTool
{
    public const string ToolName = "closePayrollYear";
    public override string Name => ToolName;
    public override string Description => "Closes or reopens a payroll year. Confirm the employer, year and requested action.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"employerId":{"type":"string"},"year":{"type":"integer"},"action":{"type":"string","enum":["close","reopen"]}},"required":["employerId","year","action"],"additionalProperties":false}
        """);

    protected override async Task<object> ExecuteAsync(Employer employer, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!int.TryParse(Read(arguments, "year"), out var year) || year is < 1 or > 9998)
        {
            return "Give a valid payroll year.";
        }

        var service = services.GetRequiredService<IPayrollFilingService>();

        return Read(arguments, "action") switch
        {
            "close" => Result(await service.CloseYearAsync(employer, year, user, cancellationToken)),
            "reopen" => Result(await service.ReopenYearAsync(employer, year, user, cancellationToken)),
            _ => "Nothing was changed. Choose close or reopen.",
        };
    }
}

internal sealed class PreparePayrollFilingTool : PayrollFilingTool
{
    public const string ToolName = "preparePayrollFiling";
    public override string Name => ToolName;
    public override string Description => "Prepares a filing from final statements. Use quarter zero for an annual form. This does not file it with an agency.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"employerId":{"type":"string"},"year":{"type":"integer"},"form":{"type":"string"},"quarter":{"type":"integer"}},"required":["employerId","year","form","quarter"],"additionalProperties":false}
        """);

    protected override async Task<object> ExecuteAsync(Employer employer, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        if (!int.TryParse(Read(arguments, "year"), out var year) || year is < 1 or > 9998)
        {
            return "Give a valid payroll year.";
        }

        if (Read(arguments, "form") is not { } form || !int.TryParse(Read(arguments, "quarter"), out var quarter) || quarter is < 0 or > 4)
        {
            return "Give a form and a quarter from zero to four.";
        }

        return Result(await services.GetRequiredService<IPayrollFilingService>().PrepareAsync(employer, form, year, quarter, user, cancellationToken));
    }
}

internal sealed class MarkPayrollFilingFiledTool : PayrollFilingTool
{
    public const string ToolName = "markPayrollFilingFiled";
    public override string Name => ToolName;
    public override string Description => "Records an already filed return and its filing date. This does not submit a return.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"employerId":{"type":"string"},"filingId":{"type":"string"},"filedOn":{"type":"string"},"reference":{"type":"string"}},"required":["employerId","filingId","filedOn"],"additionalProperties":false}
        """);

    protected override async Task<object> ExecuteAsync(Employer employer, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var filings = services.GetRequiredService<IPayrollFilingManager>();

        if (Read(arguments, "filingId") is not { } id || await filings.FindByIdAsync(id, cancellationToken) is not { } filing || filing.EmployerId != employer.ItemId)
        {
            return "No filing matches that id for this employer.";
        }

        if (!CreatePayRunTool.TryDay(arguments, "filedOn", out var day) || day is null)
        {
            return "Give the filing date as yyyy-MM-dd.";
        }

        return Result(await services.GetRequiredService<IPayrollFilingService>().MarkFiledAsync(filing, day.Value, Read(arguments, "reference"), user, cancellationToken));
    }
}

internal sealed class AmendPayrollFilingTool : PayrollFilingTool
{
    public const string ToolName = "amendPayrollFiling";
    public override string Name => ToolName;
    public override string Description => "Prepares an amended draft from a filed return for review.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"employerId":{"type":"string"},"filingId":{"type":"string"}},"required":["employerId","filingId"],"additionalProperties":false}
        """);

    protected override async Task<object> ExecuteAsync(Employer employer, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var filings = services.GetRequiredService<IPayrollFilingManager>();

        if (Read(arguments, "filingId") is not { } id || await filings.FindByIdAsync(id, cancellationToken) is not { } filing || filing.EmployerId != employer.ItemId)
        {
            return "No filing matches that id for this employer.";
        }

        return Result(await services.GetRequiredService<IPayrollFilingService>().AmendAsync(filing, user, cancellationToken));
    }
}

internal sealed class DeletePayrollFilingTool : PayrollFilingTool
{
    public const string ToolName = "deletePayrollFiling";
    public override string Name => ToolName;
    public override string Description => "Deletes a draft filing. Filed returns must be amended.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"employerId":{"type":"string"},"filingId":{"type":"string"}},"required":["employerId","filingId"],"additionalProperties":false}
        """);

    protected override async Task<object> ExecuteAsync(Employer employer, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var filings = services.GetRequiredService<IPayrollFilingManager>();

        if (Read(arguments, "filingId") is not { } id || await filings.FindByIdAsync(id, cancellationToken) is not { } filing || filing.EmployerId != employer.ItemId)
        {
            return "No filing matches that id for this employer.";
        }

        if (filing.Status != PayrollFilingStatus.Draft)
        {
            return "Nothing was deleted. Amend a filed return to correct it.";
        }

        return await filings.DeleteAsync(filing, cancellationToken) ? "The draft was deleted." : "The draft could not be deleted.";
    }
}

internal sealed class ListPayrollLiabilitiesTool : PayrollFilingTool
{
    public const string ToolName = "listPayrollLiabilities";
    public override string Name => ToolName;
    public override string Description => "Lists payroll taxes, due dates, deposits and outstanding balances for a date range, or for the current quarter without dates. Without an employerId it uses the only employer, or returns the employers to choose from.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"employerId":{"type":"string","description":"Optional. Leave it out to use the only employer, or to list the employers."},"from":{"type":"string","description":"The first day, as yyyy-MM-dd. Leave out both dates for the current quarter."},"to":{"type":"string","description":"The last day, as yyyy-MM-dd."}},"required":[],"additionalProperties":false}
        """);

    protected override bool EmployerIsOptional => true;

    protected override async Task<object> ExecuteAsync(Employer employer, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        const string invalidDates = "Give the first and last dates in order as yyyy-MM-dd.";

        if (!CreatePayRunTool.TryDay(arguments, "from", out var from) || !CreatePayRunTool.TryDay(arguments, "to", out var to))
        {
            return invalidDates;
        }

        var today = await TodayAsync(services);

        if (from is null && to is null)
        {
            from = new DateOnly(today.Year, (today.Month - 1) / 3 * 3 + 1, 1);
            to = from.Value.AddMonths(3).AddDays(-1);
        }

        if (from is null || to is null || to < from)
        {
            return invalidDates;
        }

        var periods = await services.GetRequiredService<ITaxLiabilityService>().ListAsync(employer.ItemId, from.Value, to.Value, cancellationToken);
        var deposits = await services.GetRequiredService<ITaxDepositManager>().ListAsync(employer.ItemId, from.Value, to.Value, cancellationToken);

        return JsonSerializer.Serialize(new
        {
            today,
            employer = employer.Name,
            employerId = employer.ItemId,
            from,
            to,
            periods = periods.Select(item => new { item.Jurisdiction, item.Group, item.PeriodStart, item.PeriodEnd, item.DueDate, item.Currency, item.Owed, item.Deposited, item.Balance }),
            deposits = deposits.Select(item => new { id = item.ItemId, item.Jurisdiction, item.Group, item.PeriodStart, item.PeriodEnd, item.PaidOn, item.Amount }),
        }, JsonOptions);
    }
}

internal sealed class RecordPayrollTaxDepositTool : PayrollFilingTool
{
    public const string ToolName = "recordPayrollTaxDeposit";
    public override string Name => ToolName;
    public override string Description => "Records an already paid tax deposit. This does not send money.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"employerId":{"type":"string"},"jurisdiction":{"type":"string"},"group":{"type":"string","enum":["Withholding","Unemployment","NonPayrollWithholding"]},"periodStart":{"type":"string"},"periodEnd":{"type":"string"},"paidOn":{"type":"string"},"amount":{"type":"number"},"reference":{"type":"string"}},"required":["employerId","jurisdiction","group","periodStart","periodEnd","paidOn","amount"],"additionalProperties":false}
        """);

    protected override async Task<object> ExecuteAsync(Employer employer, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var group = Read(arguments, "group");

        if (group is not (TaxLiabilityGroups.Withholding or TaxLiabilityGroups.Unemployment or TaxLiabilityGroups.NonPayrollWithholding)
            || !CreatePayRunTool.TryDay(arguments, "periodStart", out var start) || start is null
            || !CreatePayRunTool.TryDay(arguments, "periodEnd", out var end) || end is null
            || !CreatePayRunTool.TryDay(arguments, "paidOn", out var paid) || paid is null
            || !decimal.TryParse(Read(arguments, "amount"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount) || amount <= 0)
        {
            return "Nothing was recorded. Check the group, dates and positive amount.";
        }

        var deposits = services.GetRequiredService<ITaxDepositManager>();
        var deposit = await deposits.NewAsync(cancellationToken: cancellationToken);
        deposit.EmployerId = employer.ItemId;
        deposit.Jurisdiction = Read(arguments, "jurisdiction")?.ToUpperInvariant();
        deposit.Group = group;
        deposit.PeriodStart = start.Value;
        deposit.PeriodEnd = end.Value;
        deposit.PaidOn = paid.Value;
        deposit.Amount = amount;
        deposit.Reference = Read(arguments, "reference");
        deposit.RecordedBy = user.Identity?.Name;

        var validation = await deposits.ValidateAsync(deposit, cancellationToken);

        if (!validation.Succeeded)
        {
            return string.Join(" ", validation.Errors.Select(error => error.ErrorMessage));
        }

        await deposits.CreateAsync(deposit, cancellationToken);

        return JsonSerializer.Serialize(new { recorded = true, id = deposit.ItemId }, JsonOptions);
    }
}

internal sealed class DeletePayrollTaxDepositTool : PayrollFilingTool
{
    public const string ToolName = "deletePayrollTaxDeposit";
    public override string Name => ToolName;
    public override string Description => "Deletes a recorded deposit unless a filed return counts it. This cannot reverse a payment.";
    public override JsonElement JsonSchema { get; } = Schema("""
        {"type":"object","properties":{"employerId":{"type":"string"},"depositId":{"type":"string"}},"required":["employerId","depositId"],"additionalProperties":false}
        """);

    protected override async Task<object> ExecuteAsync(Employer employer, ClaimsPrincipal user, AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var deposits = services.GetRequiredService<ITaxDepositManager>();

        if (Read(arguments, "depositId") is not { } id || await deposits.FindByIdAsync(id, cancellationToken) is not { } deposit || deposit.EmployerId != employer.ItemId)
        {
            return "No deposit matches that id for this employer.";
        }

        if (await PayrollDepositUsage.IsFiledAsync(services.GetRequiredService<IPayrollFilingManager>(), deposit, cancellationToken))
        {
            return "Nothing was deleted. A filed return counts this deposit. Amend the return to correct it.";
        }

        return await deposits.DeleteAsync(deposit, cancellationToken) ? "The deposit record was deleted." : "The deposit could not be deleted.";
    }
}

[Feature(PayrollConstants.Features.AI)]
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class PayrollFilingToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    public PayrollFilingToolsStartup(IStringLocalizer<PayrollFilingToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ListPayrollFilingsTool>(ListPayrollFilingsTool.ToolName)
            .WithTitle(S["List Payroll Filings"])
            .WithDescription(S["Lists filings for an employer, optionally filtered by form and year."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<GetPayrollFilingTool>(GetPayrollFilingTool.ToolName)
            .WithTitle(S["Get Payroll Filing"])
            .WithDescription(S["Reads filing figures, checks and people without tax identifiers or home addresses."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<GetPayrollYearEndTool>(GetPayrollYearEndTool.ToolName)
            .WithTitle(S["Get Payroll Year End"])
            .WithDescription(S["Checks whether a payroll year is closed and what blocks closing it."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<ClosePayrollYearTool>(ClosePayrollYearTool.ToolName)
            .WithTitle(S["Close or Reopen Payroll Year"])
            .WithDescription(S["Closes or reopens a payroll year. Confirm the employer, year and requested action."])
            .WithCategory(S["Payroll"])
            .Selectable()
            .RequireApproval();

        services.AddCoreAITool<PreparePayrollFilingTool>(PreparePayrollFilingTool.ToolName)
            .WithTitle(S["Prepare Payroll Filing"])
            .WithDescription(S["Prepares a filing from final statements. Use quarter zero for an annual form. This does not file it with an agency."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<MarkPayrollFilingFiledTool>(MarkPayrollFilingFiledTool.ToolName)
            .WithTitle(S["Mark Payroll Filing as Filed"])
            .WithDescription(S["Records an already filed return and its filing date. This does not submit a return."])
            .WithCategory(S["Payroll"])
            .Selectable()
            .RequireApproval();

        services.AddCoreAITool<AmendPayrollFilingTool>(AmendPayrollFilingTool.ToolName)
            .WithTitle(S["Amend Payroll Filing"])
            .WithDescription(S["Prepares an amended draft from a filed return for review."])
            .WithCategory(S["Payroll"])
            .Selectable()
            .RequireApproval();

        services.AddCoreAITool<DeletePayrollFilingTool>(DeletePayrollFilingTool.ToolName)
            .WithTitle(S["Delete Payroll Filing"])
            .WithDescription(S["Deletes a draft filing. Filed returns must be amended."])
            .WithCategory(S["Payroll"])
            .Selectable()
            .RequireApproval();

        services.AddCoreAITool<ListPayrollLiabilitiesTool>(ListPayrollLiabilitiesTool.ToolName)
            .WithTitle(S["List Payroll Liabilities"])
            .WithDescription(S["Lists payroll taxes, due dates, deposits and outstanding balances for a date range."])
            .WithCategory(S["Payroll"])
            .Selectable();

        services.AddCoreAITool<RecordPayrollTaxDepositTool>(RecordPayrollTaxDepositTool.ToolName)
            .WithTitle(S["Record Payroll Tax Deposit"])
            .WithDescription(S["Records an already paid tax deposit. This does not send money."])
            .WithCategory(S["Payroll"])
            .Selectable()
            .RequireApproval();

        services.AddCoreAITool<DeletePayrollTaxDepositTool>(DeletePayrollTaxDepositTool.ToolName)
            .WithTitle(S["Delete Payroll Tax Deposit"])
            .WithDescription(S["Deletes a recorded deposit unless a filed return counts it. This cannot reverse a payment."])
            .WithCategory(S["Payroll"])
            .Selectable()
            .RequireApproval();

        services.AddAIAgent("payroll-filings-agent", agent =>
        {
            agent.DisplayText = S["Payroll Filings Agent"];
            agent.Description = S["Works with an employer's payroll taxes: lists the payroll tax filings of a quarter or year and the taxes that are due with their due dates, deposits and balances, prepares, amends and deletes returns such as Form 941, Form 940 and the W-2 forms, marks a return as filed, records tax deposits, and checks and closes the payroll year. Hand it any job about payroll tax filings, returns, deposits or liabilities that are due, or the payroll year end. Pass the form and the period when the user named them, and the employer when there are several."];
            agent.Instructions = """
                Start with listPayrollFilings and listPayrollLiabilities; don't ask for an employer or a period first. Without an employerId they use the only employer or list the employers to choose from, and listPayrollLiabilities without dates covers the current quarter. Both return today's date: count quarters and due dates from it.
                Use listPayrollFilings to find filing ids and listPayrollLiabilities for deposit ids. Ask for the employer only when there are several and the job doesn't say which.
                Preparing or amending a return makes a draft for review. Mark a filing as filed only after the caller confirms filing outside the site.
                Record deposits only after payment. Never request tax ids, bank details or passwords.
                Check year-end blockers before closing a year. When a tool asks for a password confirmation first, give the whole link as a Markdown link.
                """;
            agent.AddTools(
                ListPayrollFilingsTool.ToolName,
                GetPayrollFilingTool.ToolName,
                GetPayrollYearEndTool.ToolName,
                ClosePayrollYearTool.ToolName,
                PreparePayrollFilingTool.ToolName,
                MarkPayrollFilingFiledTool.ToolName,
                AmendPayrollFilingTool.ToolName,
                DeletePayrollFilingTool.ToolName,
                ListPayrollLiabilitiesTool.ToolName,
                RecordPayrollTaxDepositTool.ToolName,
                DeletePayrollTaxDepositTool.ToolName);
        });
    }
}
