using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

public sealed class PeopleLayerTests : IClassFixture<PeopleLayerSite>
{
    private readonly PeopleLayerSite _site;
    private readonly PeopleAnswers _answers;

    public PeopleLayerTests(PeopleLayerSite site)
    {
        _site = site;
        _answers = new ReferenceAnswers(site.Tables).People;
    }

    [Fact]
    public Task Site_HasTheStateEverySetUpHas()
        => ExpectedState.AssertAsync(_site, ReferenceLayers.People);

    [Fact]
    public async Task Timesheets_HaveTheHoursOfTheAnswers()
    {
        var actual = await _site.InTenantAsync(async services =>
        {
            var codes = (await services.GetRequiredService<IPayCodeManager>().GetAllAsync(TestContext.Current.CancellationToken)).ToDictionary(code => code.ItemId, code => code.Code, StringComparer.Ordinal);
            var (_, sheets) = await services.GetRequiredService<ITimesheetService>().PageAsync(new TimesheetQuery(), 0, 1000, TestContext.Current.CancellationToken);

            return sheets
                .Select(sheet => Describe(sheet.WorkerId, sheet.PeriodStart, sheet.Status.ToString(), sheet.ExportBatchIds.Count > 0, sheet.Lines.Select(line => (line.Date, codes[line.PayCodeId], line.Hours))))
                .Order(StringComparer.Ordinal)
                .ToList();
        });

        var expected = _answers.Timesheets.Values
            .Select(sheet => Describe(ReferenceId.For("staff", sheet.Staff), sheet.PeriodStart, sheet.Status, sheet.IsPaid, sheet.Hours.Select(entry => (entry.Key.Day, entry.Key.Code, entry.Value))))
            .Order(StringComparer.Ordinal);

        Assert.Equal(expected, actual);

        static string Describe(string staff, DateOnly start, string status, bool isPaid, IEnumerable<(DateOnly Day, string Code, decimal Hours)> lines)
            => FormattableString.Invariant($"{staff} {start:yyyy-MM-dd} {status} {(isPaid ? "paid" : "unpaid")}: {string.Join(", ", lines.Order().Select(line => FormattableString.Invariant($"{line.Day:MM-dd} {line.Code} {line.Hours:0.00}")))}");
    }

    [Fact]
    public async Task FinishedPayRuns_PaidWhatTheAnswersSay()
    {
        Assert.Equal(6, _answers.Runs.Count);

        foreach (var (key, people) in _answers.Runs)
        {
            var (run, statements) = await _site.InTenantAsync(async services =>
            {
                var found = await services.GetRequiredService<IPayRunManager>().FindByIdAsync(ReferenceId.For("pay-run", key), TestContext.Current.CancellationToken);

                return (found, await services.GetRequiredService<IPayRunService>().ListStatementsAsync(found, TestContext.Current.CancellationToken));
            });

            Assert.Equal(PayRunStatus.Paid, run.Status);
            await AssertPayAsync(key, people, statements);
        }
    }

    [Fact]
    public async Task VacationBalances_AreTheOnesOfTheAnswers()
    {
        foreach (var (staff, hours) in _answers.Vacation)
        {
            var balance = await _site.InTenantAsync(services => services.GetRequiredService<ITimeOffBalanceService>().GetBalanceAsync(ReferenceId.For("staff", staff), ReferenceId.For("time-off-policy", "vacation"), new DateOnly(2026, 12, 7), TestContext.Current.CancellationToken));

            Assert.Equal((staff, hours), (staff, balance.Current));
        }
    }

    [Fact]
    public void OneMinuteOfWorkInATable_ChangesTheAnswer()
    {
        var changed = new ReferenceAnswers(_site.Tables.With("time-changes", "tc16", "end", "18:36")).People;

        Assert.NotEqual(_answers.Current["derek-sullivan"].Gross, changed.Current["derek-sullivan"].Gross);
    }

    private async Task AssertPayAsync(string key, IReadOnlyDictionary<string, PayAnswer> people, IReadOnlyList<PayStatement> statements)
    {
        var codes = await _site.InTenantAsync(async services => (await services.GetRequiredService<IPayCodeManager>().GetAllAsync(TestContext.Current.CancellationToken)).ToDictionary(code => code.ItemId, code => code.Code, StringComparer.Ordinal));
        var actual = statements.Select(statement => Describe(
            statement.StaffMemberId,
            statement.Lines.Where(line => line.Type is PayLineType.Earning or PayLineType.Reimbursement).Select(line => (codes[line.PayCodeId], line.Hours, line.Amount)),
            statement.Lines.Where(line => line.Type == PayLineType.Deduction).Select(line => (codes[line.PayCodeId], line.Amount))));
        var expected = people.Values.Select(answer => Describe(
            ReferenceId.For("staff", answer.Staff),
            answer.PayableLines.Select(line => (line.Code, line.Hours, line.Amount)),
            answer.Deductions.Select(entry => (entry.Key, entry.Value))));

        Assert.Equal([key, .. expected.Order(StringComparer.Ordinal)], [key, .. actual.Order(StringComparer.Ordinal)]);

        static string Describe(string staff, IEnumerable<(string Code, decimal? Hours, decimal Amount)> earnings, IEnumerable<(string Code, decimal Amount)> deductions)
            => FormattableString.Invariant($"{staff}: {string.Join(", ", earnings.Order().Select(line => FormattableString.Invariant($"{line.Code} {line.Hours:0.00} {line.Amount:0.00}")))} less {string.Join(", ", deductions.Order().Select(line => FormattableString.Invariant($"{line.Code} {line.Amount:0.00}")))}");
    }
}
