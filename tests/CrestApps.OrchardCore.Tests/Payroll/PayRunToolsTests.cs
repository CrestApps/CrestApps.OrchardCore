using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.AI;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The tools that prepare a pay run up to its approval, and show runs, statements and profiles, by the names people use and
/// without a tax number or an account.
/// </summary>
public sealed class PayRunToolsTests
{
    private const string TaxId = "123456789";

    private static readonly ClaimsPrincipal _clerk = CalendarTestHarness.User("clerk", PayrollPermissions.PreparePayRuns.Name, PayrollPermissions.ViewPayRuns.Name, PayrollPermissions.ViewPayProfiles.Name);

    [Fact]
    public async Task APayRun_IsOpenedFilledCalculatedAndSubmitted_ByNames()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        await PayRunTests.SetUpAsync(harness);

        // Act
        var opened = JsonElement.Parse(await InvokeAsync(harness, new CreatePayRunTool(), _clerk, ("periodEnd", "2026-11-28")));
        var run = opened.GetProperty("run").GetProperty("run").GetString();
        var hours = await InvokeAsync(harness, new AddPayRunInputTool(), _clerk, ("run", run), ("person", "lee park"), ("payCode", "REG"), ("hours", 80));
        var bonus = await InvokeAsync(harness, new AddPayRunInputTool(), _clerk, ("run", run), ("person", "1001"), ("payCode", "BONUS"), ("amount", 250.5m), ("note", "Referral"));
        var calculated = JsonElement.Parse(await InvokeAsync(harness, new CalculatePayRunTool(), _clerk, ("run", run)));
        var shown = JsonElement.Parse(await InvokeAsync(harness, new GetPayRunTool(), _clerk, ("run", run)));
        var statement = await InvokeAsync(harness, new GetPayStatementTool(), _clerk, ("run", run), ("person", "Lee Park"));
        var submitted = JsonElement.Parse(await InvokeAsync(harness, new SubmitPayRunTool(), _clerk, ("run", run)));

        // Assert: the schedule fills in the rest of the period that holds the day given.
        Assert.Equal(("Contoso", "Every two weeks", "Draft"), (Text(opened, "run", "employer"), Text(opened, "run", "schedule"), Text(opened, "run", "status")));
        Assert.Equal(("2026-11-22", "2026-11-28", "2026-12-03"), (Text(opened, "run", "periodStart"), Text(opened, "run", "periodEnd"), Text(opened, "run", "payDate")));
        Assert.Equal("Lee Park", JsonElement.Parse(hours).GetProperty("person").GetString());
        Assert.Equal(250.5m, JsonElement.Parse(bonus).GetProperty("amount").GetDecimal());
        Assert.Equal("USD", Text(calculated, "totals", "currency"));
        Assert.Equal(1850.5m, calculated.GetProperty("totals").GetProperty("gross").GetDecimal());
        Assert.Empty(calculated.GetProperty("blockers").EnumerateArray());

        var person = Assert.Single(shown.GetProperty("people").EnumerateArray());

        Assert.Equal(("Lee Park", 1850.5m), (person.GetProperty("person").GetString(), person.GetProperty("gross").GetDecimal()));
        Assert.Equal(person.GetProperty("gross").GetDecimal() - person.GetProperty("employeeTaxes").GetDecimal(), person.GetProperty("net").GetDecimal());
        Assert.Equal(["REG", "BONUS"], shown.GetProperty("inputs").EnumerateArray().Select(input => input.GetProperty("payCode").GetString()).OrderDescending());
        Assert.Contains("\"BONUS\"", statement, StringComparison.Ordinal);
        Assert.Equal("Waiting for approval", Text(submitted, "run", "status"));
    }

    [Fact]
    public async Task ARegularRunOfAPeriodThatHasOne_IsNotOpenedAgain()
    {
        // Arrange: the run of 1 to 14 November is open.
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        // Act
        var regular = await InvokeAsync(harness, new CreatePayRunTool(), _clerk, ("periodStart", "2026-11-08"));
        var supplemental = await InvokeAsync(harness, new CreatePayRunTool(), _clerk, ("type", "Supplemental"), ("periodStart", "2026-11-08"));

        // Assert
        Assert.StartsWith($"No pay run was opened: pay run {setup.RunNumber} already pays Every two weeks", regular, StringComparison.Ordinal);
        Assert.Equal("Supplemental", Text(JsonElement.Parse(supplemental), "run", "type"));
    }

    [Fact]
    public async Task AFinalRun_PaysOnlyThePeopleNamed()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        // Act
        var opened = JsonElement.Parse(await InvokeAsync(harness, new CreatePayRunTool(), _clerk, ("type", "Final"), ("people", JsonElement.Parse("""["Lee Park"]""")), ("periodStart", "2026-11-15"), ("payDate", "2026-11-20")));
        var unknown = await InvokeAsync(harness, new CreatePayRunTool(), _clerk, ("people", JsonElement.Parse("""["Sam Ito"]""")));
        var number = Text(opened, "run", "run");
        var people = await harness.RunAsync(async services => (await services.GetRequiredService<PayrollAIRecords>().ListRunsAsync(number, TestContext.Current.CancellationToken))[0].StaffMemberIds, commit: false);

        // Assert
        Assert.Equal([setup.StaffMemberId], people);
        Assert.Equal("2026-11-20", Text(opened, "run", "payDate"));
        Assert.Contains("pays nobody called 'Sam Ito'", unknown, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheSameInput_IsNotAddedTwice_UnlessANoteSaysWhy()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);
        (string, object)[] bonus = [("run", setup.RunNumber), ("person", "Lee Park"), ("payCode", "BONUS"), ("amount", 100)];

        // Act
        await InvokeAsync(harness, new AddPayRunInputTool(), _clerk, bonus);

        var again = await InvokeAsync(harness, new AddPayRunInputTool(), _clerk, bonus);
        var second = await InvokeAsync(harness, new AddPayRunInputTool(), _clerk, [.. bonus, ("note", "A second referral")]);
        var unknownCode = await InvokeAsync(harness, new AddPayRunInputTool(), _clerk, ("run", setup.RunNumber), ("person", "Lee Park"), ("payCode", "PRIZE"), ("amount", 100));
        var empty = await InvokeAsync(harness, new AddPayRunInputTool(), _clerk, ("run", setup.RunNumber), ("person", "Lee Park"), ("payCode", "BONUS"));
        var inputs = await harness.RunAsync(async services => await services.GetRequiredService<IPayRunInputManager>().ListByRunAsync(setup.RunId), commit: false);

        // Assert
        Assert.StartsWith("Nothing was added: Lee Park already has the same", again, StringComparison.Ordinal);
        Assert.Contains("\"person\":\"Lee Park\"", second, StringComparison.Ordinal);
        Assert.Contains("BONUS", unknownCode, StringComparison.Ordinal);
        Assert.Equal("Nothing was added: Give hours or an amount.", empty);
        Assert.Equal(2, inputs.Count(input => input.PayCodeId == setup.BonusCodeId));
    }

    [Fact]
    public async Task AClerkOfOneEmployer_ListsOnlyItsRunsAndPeople()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness);
        var ofIt = Clerk(setup.EmployerId);
        var ofAnother = Clerk("fabrikam");

        // Act
        var runs = JsonElement.Parse(await InvokeAsync(harness, new ListPayRunsTool(), ofIt));
        var people = JsonElement.Parse(await InvokeAsync(harness, new ListPayProfilesTool(), ofIt, ("search", "park")));
        var otherRuns = JsonElement.Parse(await InvokeAsync(harness, new ListPayRunsTool(), ofAnother));
        var otherPeople = JsonElement.Parse(await InvokeAsync(harness, new ListPayProfilesTool(), ofAnother));
        var otherPerson = await InvokeAsync(harness, new GetPayProfileTool(), ofAnother, ("person", "Lee Park"));
        var paid = JsonElement.Parse(await InvokeAsync(harness, new ListPayRunsTool(), ofIt, ("status", "Paid")));

        // Assert
        Assert.Equal(setup.RunNumber, Assert.Single(runs.GetProperty("runs").EnumerateArray()).GetProperty("run").GetString());
        Assert.Equal("Lee Park", Assert.Single(people.GetProperty("people").EnumerateArray()).GetProperty("person").GetString());
        Assert.Equal((0, 0, 0), (otherRuns.GetProperty("total").GetInt32(), otherPeople.GetProperty("total").GetInt32(), paid.GetProperty("total").GetInt32()));
        Assert.StartsWith("Nobody called 'Lee Park'", otherPerson, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoAnswer_HoldsATaxNumberOrAnAccount()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync();
        var setup = await PayRunTests.SetUpAsync(harness, profileSetup: profile =>
        {
            profile.Distribution = [new NetPayRow { Method = NetPayMethod.BankAccount, BankAccountId = "account-9988", Split = NetPaySplit.Remainder }];

            return Task.CompletedTask;
        });

        // Act
        string[] answers =
        [
            await InvokeAsync(harness, new CalculatePayRunTool(), _clerk, ("run", setup.RunNumber)),
            await InvokeAsync(harness, new ListPayRunsTool(), _clerk),
            await InvokeAsync(harness, new GetPayRunTool(), _clerk, ("run", setup.RunNumber)),
            await InvokeAsync(harness, new GetPayStatementTool(), _clerk, ("run", setup.RunNumber), ("person", "1001")),
            await InvokeAsync(harness, new ListPayProfilesTool(), _clerk),
            await InvokeAsync(harness, new GetPayProfileTool(), _clerk, ("person", "1001")),
        ];

        // Assert
        Assert.Equal("Deposit", JsonElement.Parse(answers[5]).GetProperty("netPay")[0].GetProperty("method").GetString());

        foreach (var answer in answers)
        {
            Assert.Contains(answer, char.IsAsciiDigit);
            Assert.DoesNotContain(TaxId, answer, StringComparison.Ordinal);
            Assert.DoesNotContain("6789", answer, StringComparison.Ordinal);
            Assert.DoesNotContain("9988", answer, StringComparison.Ordinal);
        }
    }

    private static ClaimsPrincipal Clerk(string employerId)
        => CalendarTestHarness.User("clerk",
            PayrollPermissionTemplates.For(PayrollPermissions.ViewPayRuns, employerId).Name,
            PayrollPermissionTemplates.For(PayrollPermissions.ViewPayProfiles, employerId).Name);

    private static string Text(JsonElement answer, string part, string name)
        => answer.GetProperty(part).GetProperty(name).GetString();

    internal static Task<string> InvokeAsync(CalendarTestHarness harness, AIFunction tool, ClaimsPrincipal user, params (string Name, object Value)[] arguments)
        => harness.RunAsync(async services =>
        {
            var values = new AIFunctionArguments(arguments.ToDictionary(argument => argument.Name, argument => argument.Value)) { Services = new UserServices(services, user) };

            return (await tool.InvokeAsync(values, TestContext.Current.CancellationToken))?.ToString();
        });

    // The scope's services, with the signed-in user the tools read.
    private sealed class UserServices : IServiceProvider
    {
        private readonly IServiceProvider _services;
        private readonly HttpContextAccessor _accessor;

        public UserServices(IServiceProvider services, ClaimsPrincipal user)
        {
            _services = services;
            _accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext { User = user, RequestServices = services } };
        }

        public object GetService(Type serviceType)
            => serviceType == typeof(IHttpContextAccessor) ? _accessor : _services.GetService(serviceType);
    }
}
