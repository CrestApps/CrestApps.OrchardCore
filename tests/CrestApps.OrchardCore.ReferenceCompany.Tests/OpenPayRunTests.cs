using System.Security.Claims;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.ReferenceCompany.Tests;

/// <summary>
/// Prepares the pay run that is due for real, on a site of its own, and compares it with the answers.
/// </summary>
public sealed class OpenPayRunTests : IClassFixture<PeopleLayerSite>
{
    private readonly PeopleLayerSite _site;

    public OpenPayRunTests(PeopleLayerSite site)
    {
        _site = site;
    }

    [Fact]
    public async Task ThePayRunThatIsDue_PaysTheAnswers_AndStopsAtTheSamePeople()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var answers = new ReferenceAnswers(_site.Tables).People.Current;
        var runId = await _site.InTenantAsync(async services =>
        {
            var run = await services.GetRequiredService<IPayRunManager>().NewAsync(cancellationToken: cancellationToken);

            run.EmployerId = ReferenceId.For("employer", "company");
            run.PayScheduleId = ReferenceId.For("pay-schedule", "biweekly");
            run.Type = PayRunType.Regular;
            run.PeriodStart = new DateOnly(2026, 11, 22);
            run.PeriodEnd = new DateOnly(2026, 12, 5);
            run.PayDate = new DateOnly(2026, 12, 11);

            Assert.Empty((await services.GetRequiredService<IPayRunService>().OpenAsync(run, await SignInAsync(services), cancellationToken: cancellationToken)).Errors);

            return run.ItemId;
        });

        await _site.InTenantAsync(async services =>
        {
            var run = await services.GetRequiredService<IPayRunManager>().FindByIdAsync(runId, cancellationToken);

            Assert.Empty((await services.GetRequiredService<IPayRunService>().CalculateAsync(run, await SignInAsync(services), cancellationToken: cancellationToken)).Errors);

            return true;
        });

        var (issues, gross) = await _site.InTenantAsync(async services =>
        {
            var run = await services.GetRequiredService<IPayRunManager>().FindByIdAsync(runId, cancellationToken);

            return (run.Issues, (await services.GetRequiredService<IPayRunService>().ListStatementsAsync(run, cancellationToken)).ToDictionary(statement => statement.StaffMemberId, statement => statement.Gross, StringComparer.Ordinal));
        });

        foreach (var answer in answers.Values)
        {
            Assert.Equal((answer.Staff, answer.Gross), (answer.Staff, gross.GetValueOrDefault(ReferenceId.For("staff", answer.Staff))));
        }

        // Nor does it pay anyone else.
        Assert.Empty(gross.Keys.Except(answers.Keys.Select(staff => ReferenceId.For("staff", staff))));

        // Somebody on leave is only left out.
        Assert.Equal(
            answers.Values.Where(answer => answer.Blocks.Any(block => block != PayBlock.OnLeave)).Select(answer => ReferenceId.For("staff", answer.Staff)).Order(StringComparer.Ordinal),
            issues.Where(issue => issue.IsBlocker).Select(issue => issue.StaffMemberId).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));

        static async Task<ClaimsPrincipal> SignInAsync(IServiceProvider services)
            => await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync("paul.novak"));
    }
}
