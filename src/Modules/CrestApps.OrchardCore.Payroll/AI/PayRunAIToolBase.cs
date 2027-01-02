using System.Globalization;
using System.Security.Claims;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Payroll.AI;

/// <summary>
/// A tool that works with pay runs.
/// </summary>
internal abstract class PayRunAIToolBase : PayrollAIToolBase
{
    /// <summary>
    /// How many people or runs one answer lists.
    /// </summary>
    protected const int PageSize = 50;

    /// <summary>
    /// Finds the pay run the 'run' argument names. The access rule of the tool already refused a run the caller may not use.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The run, or <see langword="null"/>.</returns>
    protected internal static async Task<PayRun> FindRunAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var runs = Read(arguments, "run") is { } number
            ? await services.GetRequiredService<PayrollAIRecords>().ListRunsAsync(number, cancellationToken)
            : [];

        return runs.Count > 0 ? runs[0] : null;
    }

    /// <summary>
    /// Finds the pay statement whose number the call gives.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The statement, or <see langword="null"/>.</returns>
    protected internal static async Task<PayStatement> FindStatementAsync(AIFunctionArguments arguments, IServiceProvider services, CancellationToken cancellationToken)
    {
        var statements = Read(arguments, "statement") is { } number
            ? await services.GetRequiredService<PayrollAIRecords>().ListStatementsAsync(number, cancellationToken)
            : [];

        return statements.Count > 0 ? statements[0] : null;
    }

    /// <summary>
    /// Finds the one person an employer pays who is called something.
    /// </summary>
    /// <param name="text">What the caller calls the person.</param>
    /// <param name="employerId">The employer.</param>
    /// <param name="services">The services.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The person, or why there is not exactly one.</returns>
    protected static async Task<(PayrollAIPerson Person, string Error)> FindPersonAsync(string text, string employerId, IServiceProvider services, CancellationToken cancellationToken)
    {
        var people = await services.GetRequiredService<PayrollAIRecords>().ListPeopleAsync([employerId], cancellationToken);

        return PickPerson(text, people);
    }

    /// <summary>
    /// Picks the one person who is called something.
    /// </summary>
    /// <param name="text">What the caller calls the person.</param>
    /// <param name="people">The people of one employer.</param>
    /// <returns>The person, or why there is not exactly one.</returns>
    protected static (PayrollAIPerson Person, string Error) PickPerson(string text, IReadOnlyList<PayrollAIPerson> people)
    {
        var matches = PayrollAIRecords.FindPeople(people, text);

        return matches.Count switch
        {
            0 => (null, $"The employer pays nobody called '{text}'. Use listPayProfiles to find the person; someone who is not listed needs a pay profile first."),
            1 => (matches[0], null),
            _ => (null, $"The employer pays more than one person called '{text}'. Ask which one, then give the employee number: {string.Join(", ", matches.Select(match => match.Staff?.EmployeeNumber ?? "none"))}."),
        };
    }

    /// <summary>
    /// Lists the people paid by the employers the caller may view the pay profiles of, or by the one the 'employer' argument
    /// names.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services.</param>
    /// <param name="user">The caller.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The people, by name.</returns>
    protected static async Task<IReadOnlyList<PayrollAIPerson>> ListViewedPeopleAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var records = services.GetRequiredService<PayrollAIRecords>();
        var employers = await records.ListEmployersAsync(user, PayrollPermissions.ViewPayProfiles, cancellationToken);

        if (Read(arguments, "employer") is { } text)
        {
            employers = PayrollAIRecords.FindEmployer(employers, text) is { } employer ? [employer] : [];
        }

        return await records.ListPeopleAsync([.. employers.Select(employer => employer.ItemId)], cancellationToken);
    }

    /// <summary>
    /// Finds the one person a call names among those whose pay profile the user may see.
    /// </summary>
    /// <param name="text">The name or employee number.</param>
    /// <param name="arguments">The arguments, whose employer narrows the search.</param>
    /// <param name="services">The services.</param>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The person, or what to ask when nobody or more than one fits.</returns>
    protected static async Task<(PayrollAIPerson Person, string Error)> FindViewedPersonAsync(string text, AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var matches = PayrollAIRecords.FindPeople(await ListViewedPeopleAsync(arguments, services, user, cancellationToken), text);

        if (matches.Count == 1)
        {
            return (matches[0], null);
        }

        if (matches.Count == 0)
        {
            return (null, $"Nobody called '{text}' has a pay profile the user may see. Use listPayProfiles to find the person.");
        }

        var names = services.GetRequiredService<PayrollNames>();
        var choices = new List<string>();

        foreach (var match in matches)
        {
            choices.Add($"{match.Name}, employee number {match.Staff?.EmployeeNumber ?? "none"}, paid by {await names.EmployerAsync(match.Profile.EmployerId)}");
        }

        return (null, $"'{text}' fits more than one pay profile. Ask which one, then give the employee number and the employer: {string.Join("; ", choices)}.");
    }

    /// <summary>
    /// Says what a run is and how far it is, without any amount.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="employer">The employer.</param>
    /// <param name="schedule">The name of the pay schedule, or <see langword="null"/>.</param>
    /// <returns>The run, for an answer.</returns>
    protected static object Describe(PayRun run, string employer, string schedule)
        => new
        {
            run = run.Number,
            title = run.Title,
            employer,
            schedule,
            type = run.Type.ToString(),
            status = Describe(run.Status),
            periodStart = Day(run.PeriodStart),
            periodEnd = Day(run.PeriodEnd),
            payDate = Day(run.PayDate),
            blockers = run.Issues.Count(issue => issue.IsBlocker),
        };

    /// <summary>
    /// Says how far a run is, in the words of the pay runs page.
    /// </summary>
    /// <param name="status">The status.</param>
    /// <returns>The words.</returns>
    protected static string Describe(PayRunStatus status)
        => status switch
        {
            PayRunStatus.PendingApproval => "Waiting for approval",
            PayRunStatus.PartiallyPaid => "Partly paid",
            PayRunStatus.Canceled => "Cancelled",
            _ => status.ToString(),
        };

    /// <summary>
    /// Writes the totals of a run.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="currency">The employer's currency.</param>
    /// <returns>The totals, for an answer.</returns>
    protected static object DescribeTotals(PayRun run, string currency)
        => new
        {
            currency,
            people = run.Totals.Statements,
            gross = run.Totals.Gross,
            employeeTaxes = run.Totals.EmployeeTaxes,
            employerTaxes = run.Totals.EmployerTaxes,
            deductions = run.Totals.Deductions,
            employerContributions = run.Totals.EmployerContributions,
            reimbursements = run.Totals.Reimbursements,
            net = run.Totals.Net,
            cashNeeded = run.Totals.CashNeeded,
        };

    /// <summary>
    /// Writes what is wrong with a run, with the names of the people.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="services">The services.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The blockers and the warnings, for an answer.</returns>
    protected static async Task<(IReadOnlyList<object> Blockers, IReadOnlyList<object> Warnings)> DescribeIssuesAsync(PayRun run, IServiceProvider services, CancellationToken cancellationToken)
    {
        var staff = await services.GetRequiredService<PayrollAIRecords>().GetStaffAsync(run.Issues.Select(issue => issue.StaffMemberId), cancellationToken);
        var issues = run.Issues.ToLookup(issue => issue.IsBlocker, issue => (object)new
        {
            person = issue.StaffMemberId is null ? null : staff.GetValueOrDefault(issue.StaffMemberId)?.DisplayName ?? issue.StaffMemberId,
            problem = issue.Message,
            payLater = issue.CanPayLater ? "addPayRunInput with 0 hours for this person, and a pay code paid by the hour, leaves them for a later run" : null,
            paidAnotherWay = issue.LeftByRunId is null ? null : "no tool does this: a person chooses 'Don't pay these hours' on the run's page. 0 hours only leaves them for a later run again",
        });

        return ([.. issues[true]], [.. issues[false]]);
    }

    /// <summary>
    /// Reads a day. Nothing given is no day.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name of the argument.</param>
    /// <param name="day">The day, or <see langword="null"/>.</param>
    /// <returns><see langword="false"/> when what was given is not a day.</returns>
    protected static bool TryReadDay(AIFunctionArguments arguments, string name, out DateOnly? day)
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

    /// <summary>
    /// Reads a number. Nothing given is no number.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name of the argument.</param>
    /// <param name="number">The number, or <see langword="null"/>.</param>
    /// <returns><see langword="false"/> when what was given is not a number.</returns>
    protected static bool TryReadNumber(AIFunctionArguments arguments, string name, out decimal? number)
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

    /// <summary>
    /// Reads true or false. Nothing given is neither.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The name of the argument.</param>
    /// <param name="flag">The value, or <see langword="null"/>.</param>
    /// <returns><see langword="false"/> when what was given is not true or false.</returns>
    protected static bool TryReadFlag(AIFunctionArguments arguments, string name, out bool? flag)
    {
        flag = null;

        if (Read(arguments, name) is not { } text)
        {
            return true;
        }

        if (!bool.TryParse(text, out var parsed))
        {
            return false;
        }

        flag = parsed;

        return true;
    }

    /// <summary>
    /// Reads the page to show, from 1.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The page.</returns>
    protected static int ReadPage(AIFunctionArguments arguments)
        => AIModuleTools.ReadPaging(arguments).Page;
}
