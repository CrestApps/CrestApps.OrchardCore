using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Invoicing.AI;

/// <summary>
/// What the tools that let recurring plans bill agree on: nothing is started, resumed or run before the user was shown who
/// is billed what, when and how, and only while that is still so.
/// </summary>
internal static class RecurringPlanPreviews
{
    /// <summary>
    /// Starts a draft plan.
    /// </summary>
    public const string Activate = "activate";

    /// <summary>
    /// Resumes a paused plan.
    /// </summary>
    public const string Resume = "resume";

    /// <summary>
    /// Makes the invoices of the runs that are due.
    /// </summary>
    public const string Run = "run";

    /// <summary>
    /// How many runs of a plan one call makes.
    /// </summary>
    public const int MaxRuns = 12;

    private const string Purpose = "recurring-plan";

    /// <summary>
    /// Says why an action can't be done on a plan as it is.
    /// </summary>
    /// <param name="plan">The plan.</param>
    /// <param name="action">The action.</param>
    /// <returns>The reason, or <see langword="null"/>.</returns>
    public static string Refuse(RecurringPlan plan, string action)
        => (action, plan?.Status) switch
        {
            (_, null) => "the plan is gone.",
            (Activate, not RecurringPlanStatus.Draft) => "only a draft plan can be started.",
            (Resume, not RecurringPlanStatus.Paused) => "only a paused plan can be resumed.",
            (Run, not RecurringPlanStatus.Active) => "only an active plan makes invoices.",
            _ => null,
        };

    /// <summary>
    /// Works out what an action on plans would bill.
    /// </summary>
    /// <param name="services">The services of a unit of work that saves nothing.</param>
    /// <param name="action">The action.</param>
    /// <param name="plans">The plans, as they are stored now.</param>
    /// <param name="today">Today's date in the site's time zone.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What each plan would bill.</returns>
    public static async Task<IReadOnlyList<RecurringPlanPreview>> ReadAsync(IServiceProvider services, string action, IReadOnlyList<RecurringPlan> plans, DateOnly today, CancellationToken cancellationToken)
    {
        var service = services.GetRequiredService<IRecurringPlanService>();
        var previews = new List<RecurringPlanPreview>();

        foreach (var plan in plans)
        {
            previews.Add(await ReadAsync(services, service, action, plan, today, cancellationToken));
        }

        return previews;
    }

    // One plan that can't be worked out is said, and doesn't keep the others from being shown and run.
    private static async Task<RecurringPlanPreview> ReadAsync(IServiceProvider services, IRecurringPlanService service, string action, RecurringPlan plan, DateOnly today, CancellationToken cancellationToken)
    {
        try
        {
            // The runs missed while a plan is paused are skipped; those a draft starts behind with are made.
            IReadOnlyList<DateOnly> upcoming = action == Resume
                ? DefaultRecurringPlanService.NextOnOrAfter(plan, plan.NextRunDate is { } next && next > today ? next : today) is { } resumed ? [resumed] : []
                : service.GetUpcoming(plan, MaxRuns + 1);
            var due = upcoming.Where(date => date <= today).ToList();
            var runs = await service.PreviewRunsAsync(plan, [.. due.Take(MaxRuns), .. upcoming.Where(date => date > today).Take(1)], cancellationToken);

            return new RecurringPlanPreview(
                plan,
                [.. runs.Where(run => run.Occurrence <= today)],
                runs.FirstOrDefault(run => run.Occurrence > today),
                due.Count > MaxRuns);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(RecurringPlanPreviews)).LogError(exception, "What recurring plan '{PlanId}' would bill couldn't be worked out.", plan.ItemId);

            return new RecurringPlanPreview(plan, [], null, false, "What it would bill couldn't be worked out. Check the plan's page.");
        }
    }

    /// <summary>
    /// Says which plan couldn't be worked out and why, for an answer.
    /// </summary>
    /// <param name="preview">The preview that has a problem.</param>
    /// <returns>The values to write.</returns>
    public static object DescribeProblem(RecurringPlanPreview preview)
        => new { planId = preview.Plan.ItemId, plan = preview.Plan.Name, errors = new[] { preview.Problem } };

    /// <summary>
    /// Gives a token for what was shown to the user.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="action">The action.</param>
    /// <param name="previews">What the plans would bill.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The token and when it expires, or nothing when the site can't keep tokens now.</returns>
    public static Task<(string Token, string ExpiresAt)> IssueAsync(IServiceProvider services, string action, IReadOnlyList<RecurringPlanPreview> previews, CancellationToken cancellationToken)
        => AIActionPreviews.IssueAsync(services, Purpose, Fingerprint(action, previews), cancellationToken);

    /// <summary>
    /// Uses up the token of a preview, when the plans would still bill what was shown.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="token">The token.</param>
    /// <param name="action">The action.</param>
    /// <param name="previews">What the plans would bill now.</param>
    /// <param name="refused">How a refusal starts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why the tool can't go on, or <see langword="null"/>.</returns>
    public static Task<string> TakeAsync(IServiceProvider services, string token, string action, IReadOnlyList<RecurringPlanPreview> previews, string refused, CancellationToken cancellationToken)
        => AIActionPreviews.TakeAsync(services, Purpose, token, Fingerprint(action, previews), refused, PreviewRecurringPlanTool.TheName, cancellationToken);

    // The plans, and who is billed what by the runs that are due. What a later run adds, such as the usage until then, isn't
    // known yet, so it doesn't count.
    private static string Fingerprint(string action, IReadOnlyList<RecurringPlanPreview> previews)
        => AIActionPreviews.Fingerprint(new
        {
            action,
            plans = previews.Select(preview => new
            {
                preview.Plan,
                preview.HasMoreDue,
                Due = preview.Due.Select(run => new
                {
                    run.Occurrence,
                    run.NeedsApproval,
                    run.Message,
                    run.Invoice?.BillTo?.Party,
                    run.Invoice?.BillTo?.Contact,
                    run.Invoice?.BillTo?.CopyTo,
                    run.Invoice?.Currency,
                    run.Invoice?.AutoCharge,
                    run.Invoice?.Totals?.Total,
                    Lines = run.Invoice?.Lines.Select(line => new { line.Name, line.Quantity, line.UnitPrice, line.Total }),
                }),
            }),
        });
}
