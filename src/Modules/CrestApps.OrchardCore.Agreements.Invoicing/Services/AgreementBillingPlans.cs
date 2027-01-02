using CrestApps.Core.Support;
using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Invoicing.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Invoicing.Core.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Keeps the recurring plans of an agreement, one for each frequency and timing of its lines, and runs what is due.
/// </summary>
internal sealed class AgreementBillingPlans
{
    private readonly AgreementBillingWork _work;
    private readonly ILogger _logger;

    public AgreementBillingPlans(
        AgreementBillingWork work,
        ILogger<AgreementBillingPlans> logger)
    {
        _work = work;
        _logger = logger;
    }

    // Keeps one recurring plan for each frequency and timing of the lines that go on, which follows the agreement's
    // state.
    public async Task<IReadOnlyList<string>> PreparePlansAsync(string agreementId, CancellationToken cancellationToken)
    {
        var run = new List<string>();
        var commands = new List<(string PlanId, Func<IRecurringPlanService, DateOnly, Task<RecurringPlanResult>> Command)>();

        await _work.RunAsync(async services =>
        {
            var (agreement, record) = await AgreementBillingWork.LoadAsync(services, agreementId, cancellationToken);
            var manager = services.GetRequiredService<IRecurringPlanManager>();
            var settings = await AgreementBillingWork.SettingsAsync(services);
            var today = await AgreementBillingWork.TodayAsync(services);
            var changed = false;
            var lastDay = AgreementPeriods.LastDayOf(agreement);
            var groups = agreement.Status is AgreementStatus.Active or AgreementStatus.Paused && !string.IsNullOrEmpty(record.Currency)
                ? (agreement.Additions ?? [])
                    .Where(addition => !(addition.End < today))
                    .GroupBy(AgreementBillingCalculator.PlanKeyOf, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal)
                : [];

            var ran = new Dictionary<string, DateOnly>(StringComparer.Ordinal);

            foreach (var (key, planId) in record.Plans.ToList())
            {
                var plan = await manager.FindByIdAsync(planId, cancellationToken);
                var isOver = plan is null or { Status: RecurringPlanStatus.Completed or RecurringPlanStatus.Canceled };

                if (isOver && groups.TryGetValue(key, out var lines))
                {
                    var lastRun = plan?.Runs is { Count: > 0 } runs ? runs.Max(run => run.Occurrence) : (DateOnly?)null;

                    // A plan that ran for the last time, on the agreement's last run day, is done: another one is only made
                    // when a run day comes after it, such as when the agreement got a later end.
                    if (plan?.Status == RecurringPlanStatus.Completed && lastRun is { } day
                        && lastDay < AgreementBillingCalculator.RunDayOnOrAfter(lines[0].Frequency, lines[0].Timing, day.AddDays(1)))
                    {
                        groups.Remove(key);

                        continue;
                    }

                    ran[key] = lastRun?.AddDays(1) ?? DateOnly.MinValue;
                    record.Plans.Remove(key);
                    changed = true;
                }
                else if (!isOver && !groups.ContainsKey(key))
                {
                    // The invoices still due are made on their own; the plan stays on the record to be looked up.
                    commands.Add((planId, (service, _) => service.CancelAsync(planId, cancellationToken)));
                }
            }

            foreach (var (key, additions) in groups)
            {
                var first = additions[0];
                var plan = record.Plans.TryGetValue(key, out var planId) ? await manager.FindByIdAsync(planId, cancellationToken) : null;
                var isNew = plan is null;

                if (isNew)
                {
                    var from = Latest(today, agreement.StartDate, record.BillFrom, ran.GetValueOrDefault(key), additions.Min(addition => addition.Start ?? agreement.StartDate));
                    var start = AgreementBillingCalculator.RunDayOnOrAfter(first.Frequency, first.Timing, from);

                    // What falls before the next whole period is billed on an invoice of its own.
                    if (lastDay < start || agreement.Status != AgreementStatus.Active)
                    {
                        continue;
                    }

                    plan = await manager.NewAsync(cancellationToken: cancellationToken);
                    plan.Source = AgreementInvoicingConstants.PlanSource;
                    plan.SourceType = AgreementsConstants.RecordKind;
                    plan.SourceId = agreement.ItemId;
                    plan.StartDate = start;
                    plan.Rule = AgreementBillingCalculator.RuleOf(first.Frequency, first.Timing);
                }

                if (!await FillAsync(services, plan, agreement, record, additions, settings, lastDay, cancellationToken) && !isNew)
                {
                    // Nothing about it changed.
                }
                else if (isNew)
                {
                    await manager.CreateAsync(plan, cancellationToken);
                    record.Plans[key] = plan.ItemId;
                    changed = true;
                }
                else
                {
                    if (plan.Status == RecurringPlanStatus.Active && plan.NextRunDate is { } next)
                    {
                        plan.NextRunDate = DefaultRecurringPlanService.NextOnOrAfter(plan, next);
                        plan.Status = plan.NextRunDate is null ? RecurringPlanStatus.Completed : plan.Status;
                    }

                    await manager.UpdateAsync(plan, null, cancellationToken);
                    changed = true;
                }

                var id = plan.ItemId;

                switch (plan.Status)
                {
                    case RecurringPlanStatus.Draft when agreement.Status == AgreementStatus.Active:
                        commands.Add((id, (service, _) => service.ActivateAsync(id, cancellationToken)));
                        break;
                    case RecurringPlanStatus.Paused when agreement.Status == AgreementStatus.Active:
                        commands.Add((id, (service, day) => service.ResumeAsync(id, day, cancellationToken)));
                        break;
                    case RecurringPlanStatus.Active when agreement.Status == AgreementStatus.Paused:
                        commands.Add((id, (service, _) => service.PauseAsync(id, cancellationToken)));
                        break;
                }

                if (agreement.Status == AgreementStatus.Active)
                {
                    run.Add(id);
                }
            }

            if (changed)
            {
                await AgreementBillingWork.SaveAsync(services, record, cancellationToken);
            }
        });

        foreach (var (planId, command) in commands)
        {
            await _work.RunAsync(async services =>
            {
                var done = await command(services.GetRequiredService<IRecurringPlanService>(), await AgreementBillingWork.TodayAsync(services));

                if (!done.Succeeded && _logger.IsEnabled(LogLevel.Warning))
                {
                    _logger.LogWarning("The recurring plan {PlanId} of the agreement {AgreementId} couldn't follow it: {Errors}", planId.SanitizeLogValue(), agreementId.SanitizeLogValue(), string.Join(" ", done.Errors).SanitizeLogValue());
                }
            });
        }

        return run;
    }

    // Writes on a plan what it takes from the agreement. The lines only show what is expected: each run works out its own.
    private static async Task<bool> FillAsync(
        IServiceProvider services,
        RecurringPlan plan,
        Agreement agreement,
        AgreementBillingRecord record,
        List<AgreementAddition> additions,
        AgreementBillingSettings settings,
        DateOnly? lastDay,
        CancellationToken cancellationToken)
    {
        var invoicing = await services.GetRequiredService<ISiteService>().GetSettingsAsync<InvoicingSettings>();
        var today = await AgreementBillingWork.TodayAsync(services);
        var sources = services.GetServices<IAdditionQuantitySource>();
        var before = Shape(plan);

        plan.Name = AgreementInvoiceBuilder.NameOf(agreement);
        plan.Mode = record.CollectionMode == AgreementCollectionMode.AutoPay
            ? RecurringPlanMode.IssueAndCharge
            : settings.SendInvoices ? RecurringPlanMode.IssueAndSend : RecurringPlanMode.Issue;
        plan.EndDate = lastDay;
        plan.Currency = record.Currency;
        plan.PricesIncludeTax = invoicing.PricesIncludeTax;
        plan.PaymentTermId = settings.PaymentTermId;
        plan.BillTo ??= new DocumentParty();
        plan.BillTo.Party = AgreementInvoiceBuilder.PayerOf(agreement);

        var lines = new List<DocumentLine>();

        foreach (var addition in additions)
        {
            var quantity = await AgreementAdditionCalculator.ReadQuantityAsync(agreement, addition, today, sources, cancellationToken) ?? addition.Quantity;

            lines.Add(AgreementProductTax.WriteAgreed(addition, new DocumentLine
            {
                Id = addition.Id,
                Kind = DocumentLineKind.Service,
                ProductId = addition.ProductId,
                Name = string.IsNullOrWhiteSpace(addition.Description) ? plan.Name : addition.Description,
                Quantity = quantity > 0 ? quantity : 1,
                UnitPrice = quantity > 0 ? addition.UnitPrice : 0,
                SourceType = AgreementsConstants.RecordKind,
                SourceId = agreement.ItemId,
            }));
        }

        await services.GetRequiredService<AgreementProductTax>().ApplyAsync(lines, cancellationToken);
        plan.Lines = lines;

        if (Shape(plan) == before)
        {
            return false;
        }

        await InvoiceCalculation.ApplyAsync(services.GetRequiredService<IDocumentCalculator>(), plan, invoicing, issueDate: null, cancellationToken);

        return true;

        static string Shape(RecurringPlan plan)
            => string.Join('\n', new object[] { plan.Name, plan.Mode, plan.EndDate, plan.Currency, plan.PricesIncludeTax, plan.PaymentTermId, plan.BillTo?.Party }
                .Concat(plan.Lines.SelectMany(line => new object[] { line.Id, line.ProductId, line.TaxCategoryCode, line.TaxTreatment, line.Name, line.Quantity.ToString("0.######"), line.UnitPrice.ToString("0.######") })));
    }

    public async Task RunPlansAsync(IReadOnlyList<string> planIds, AgreementBillingResult result, CancellationToken cancellationToken)
    {
        foreach (var planId in planIds)
        {
            await _work.RunAsync(async services =>
            {
                var today = await AgreementBillingWork.TodayAsync(services);

                if (await services.GetRequiredService<IRecurringPlanManager>().FindByIdAsync(planId, cancellationToken) is not { Status: RecurringPlanStatus.Active, NextRunDate: { } next } || next > today)
                {
                    return;
                }

                // A run that fails leaves what it was to bill to the next step, which says what is wrong.
                var run = await services.GetRequiredService<IRecurringPlanService>().RunAsync(planId, today, cancellationToken);

                result.InvoiceIds.AddRange(run.Invoices.Select(invoice => invoice.ItemId));
            });
        }
    }

    internal static DateOnly Latest(params DateOnly[] days)
        => days.Max();
}
