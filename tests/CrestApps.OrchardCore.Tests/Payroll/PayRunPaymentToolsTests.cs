using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Approvals.Core.Services;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.AI;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Disbursements;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The tools that pay a pay run, cancel it, take an input out of it, and void or pay again what it paid, with what the
/// approval card says before each one.
/// </summary>
public sealed class PayRunPaymentToolsTests
{
    private static readonly ClaimsPrincipal _manager = CalendarTestHarness.User(
        "manager",
        PayrollPermissions.PreparePayRuns.Name,
        PayrollPermissions.ProcessPayRuns.Name,
        PayrollPermissions.VoidPayStatements.Name,
        PayrollPermissions.ViewPayRuns.Name,
        PayrollPermissions.ViewPayProfiles.Name);

    [Fact]
    public async Task ARunThatIsNotApproved_IsNotPaid_AndTheAnswerSaysWhoMustApproveIt()
    {
        // Arrange: the preparer may approve pay runs too, but not this one.
        await using var harness = await CreateAsync();
        var setup = await PayRunTests.SetUpAsync(harness);
        var preparer = CalendarTestHarness.User("preparer", PayrollPermissions.PreparePayRuns.Name, PayrollPermissions.ApprovePayRuns.Name, PayrollPermissions.ProcessPayRuns.Name);

        // Act
        var draft = await CallAsync(harness, new ProcessPayRunTool(), ("run", setup.RunNumber));

        await PayRunToolsTests.InvokeAsync(harness, new CalculatePayRunTool(), preparer, ("run", setup.RunNumber));

        var calculated = await CallAsync(harness, new ProcessPayRunTool(), ("run", setup.RunNumber));

        await PayRunToolsTests.InvokeAsync(harness, new SubmitPayRunTool(), preparer, ("run", setup.RunNumber));

        var card = await SayAsync(harness, ProcessPayRunTool.ToolName, ("run", setup.RunNumber));
        var waiting = await PayRunToolsTests.InvokeAsync(harness, new ProcessPayRunTool(), preparer, ("run", setup.RunNumber));
        var (status, eligibility) = await harness.RunAsync(async services =>
        {
            var run = await services.GetRequiredService<IPayRunManager>().FindByIdAsync(setup.RunId);
            var request = await services.GetRequiredService<IApprovalRequestManager>().FindByIdAsync(run.ApprovalRequestId);

            return (run.Status, await services.GetRequiredService<IApprovalService>().GetEligibilityAsync(request, preparer));
        }, commit: false);

        // Assert
        Assert.StartsWith($"Pay run {setup.RunNumber} was not processed: Only an approved pay run is processed", draft, StringComparison.Ordinal);
        Assert.EndsWith("It has to be calculated, submitted and approved first.", draft, StringComparison.Ordinal);
        Assert.EndsWith("It has to be submitted for approval with submitPayRun, and approved, first.", calculated, StringComparison.Ordinal);
        Assert.Equal($"This will be refused: pay run {setup.RunNumber} still waits for approval by one of: Ana Approver.", card);
        Assert.EndsWith("It waits for approval on its page, by one of: Ana Approver.", waiting, StringComparison.Ordinal);
        Assert.Equal(PayRunStatus.PendingApproval, status);
        Assert.False(eligibility.CanDecide);
    }

    [Fact]
    public async Task AnApprovedRun_IsPaidOnce()
    {
        // Arrange
        var (harness, setup, context) = await ApprovedAsync();
        await using var _ = harness;

        // Act
        var card = await SayAsync(harness, ProcessPayRunTool.ToolName, ("run", setup.RunNumber));
        var processed = JsonElement.Parse(await CallAsync(harness, new ProcessPayRunTool(), ("run", setup.RunNumber)));
        var again = await CallAsync(harness, new ProcessPayRunTool(), ("run", setup.RunNumber));
        var cardAgain = await SayAsync(harness, ProcessPayRunTool.ToolName, ("run", setup.RunNumber));
        var cancelled = await CallAsync(harness, new CancelPayRunTool(), ("run", setup.RunNumber));

        // Assert
        Assert.Equal($"Process pay run {setup.RunNumber} of Contoso and pay 1 person $1,500.80 USD net, with the pay date {new DateOnly(2026, 11, 20):d}. It costs $1,600.00 USD with taxes and contributions. The pay statement becomes final.", card);
        Assert.Equal("Paid", processed.GetProperty("run").GetProperty("status").GetString());
        Assert.Equal(1500.80m, processed.GetProperty("totals").GetProperty("net").GetDecimal());
        Assert.Equal(1, processed.GetProperty("paidStatements").GetInt32());
        Assert.Empty(processed.GetProperty("problems").EnumerateArray());
        Assert.StartsWith($"Pay run {setup.RunNumber} was not processed:", again, StringComparison.Ordinal);
        Assert.Equal($"This will be refused: pay run {setup.RunNumber} was paid or cancelled already.", cardAgain);
        Assert.Contains("void its statements instead", cancelled, StringComparison.Ordinal);
        Assert.Single(context.Checks.Store.Entries);
    }

    [Fact]
    public async Task ARunThatCouldNotPayEveryone_SaysWhy_AndPaysWhatIsLeft()
    {
        // Arrange: nothing pays by check yet.
        var context = new DisbursementsTestContext();
        var origin = await context.Checks.BusinessAccountAsync();
        var checks = new SwitchablePaymentMethod();
        await using var harness = await CreateAsync(services => services.AddSingleton<IPayStatementPaymentMethod>(checks));
        var setup = await PayRunTests.SetUpAsync(harness, employerSetup: employer => employer.FundingBankAccountId = origin.ItemId);

        await PayRunProcessingTests.ApproveAsync(harness, setup);

        // Act
        var first = JsonElement.Parse(await CallAsync(harness, new ProcessPayRunTool(), ("run", setup.RunNumber)));
        var card = await SayAsync(harness, ProcessPayRunTool.ToolName, ("run", setup.RunNumber));

        checks.Works = true;

        var second = JsonElement.Parse(await CallAsync(harness, new ProcessPayRunTool(), ("run", setup.RunNumber)));

        // Assert
        Assert.Contains("The printer is out.", Assert.Single(first.GetProperty("problems").EnumerateArray()).GetString(), StringComparison.Ordinal);
        Assert.NotEqual("Paid", first.GetProperty("run").GetProperty("status").GetString());
        Assert.Equal($"Pay what is left of pay run {setup.RunNumber} of Contoso: 1 payment, $1,500.80 USD.", card);
        Assert.Equal("Paid", second.GetProperty("run").GetProperty("status").GetString());
        Assert.Equal(1, checks.Paid);
    }

    [Fact]
    public async Task PayingTheLastFailedPaymentAgain_FinishesTheRun()
    {
        // Arrange
        var checks = new SwitchablePaymentMethod();
        var observer = new PayRunProcessingTests.RecordingRunObserver();
        var (harness, setup, number) = await FailedAsync(checks, services => services.AddSingleton<IPayRunObserver>(observer));
        await using var _ = harness;

        observer.Changes.Clear();
        checks.Works = true;

        // Act
        var card = await SayAsync(harness, ReissuePayStatementPaymentTool.ToolName, ("statement", number), ("reason", "The printer works again"));
        var paid = JsonElement.Parse(await CallAsync(harness, new ReissuePayStatementPaymentTool(), ("statement", number), ("reason", "The printer works again")));

        var run = JsonElement.Parse(await CallAsync(harness, new GetPayRunTool(), ("run", setup.RunNumber)));

        // Assert
        Assert.Equal($"Pay the $1,500.80 USD of Lee Park on pay statement {number} by check. It did not go out before. Reason: The printer works again", card);
        Assert.Equal("The payment that had not gone out is paid now.", paid.GetProperty("result").GetString());
        Assert.Equal("Paid", run.GetProperty("run").GetProperty("status").GetString());
        Assert.Equal(PayRunChangeKind.Paid, Assert.Single(observer.Changes).Kind);
        Assert.Equal(1, checks.Paid);
    }

    [Fact]
    public async Task APaymentThatWentOutJustBeforeTheSiteStopped_IsNotPaidAnew()
    {
        // Arrange: it failed once, and the second time the site stops before it writes down that the payment went out.
        var checks = new SwitchablePaymentMethod();
        var (harness, setup, number) = await FailedAsync(checks);
        await using var _ = harness;

        checks.Works = true;
        checks.StopsAfterPaying = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => CallAsync(harness, new ProcessPayRunTool(), ("run", setup.RunNumber)));
        checks.StopsAfterPaying = false;

        // Act
        var card = await SayAsync(harness, ReissuePayStatementPaymentTool.ToolName, ("statement", number), ("reason", "It failed"));
        var anew = await CallAsync(harness, new ReissuePayStatementPaymentTool(), ("statement", number), ("reason", "It failed"));
        var onThePage = await harness.RunAsync(async services =>
        {
            var service = services.GetRequiredService<IPayRunService>();
            var statement = Assert.Single(await service.ListStatementsAsync(await services.GetRequiredService<IPayRunManager>().FindByIdAsync(setup.RunId)));

            return await service.ReissuePaymentAsync(statement, 0, _manager, "It failed");
        });

        // Assert
        Assert.StartsWith("This will be refused:", card, StringComparison.Ordinal);
        Assert.StartsWith("Nothing was paid again: that payment was not made yet", anew, StringComparison.Ordinal);
        Assert.StartsWith("That payment was not made yet", Assert.Single(onThePage.Errors), StringComparison.Ordinal);
        Assert.Equal(1, checks.Paid);
    }

    [Fact]
    public async Task ACalculatedRun_IsCancelled_AndPaysNobody()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var setup = await PayRunTests.SetUpAsync(harness);
        var empty = await SayAsync(harness, CancelPayRunTool.ToolName, ("run", setup.RunNumber));

        await PayRunToolsTests.InvokeAsync(harness, new CalculatePayRunTool(), _manager, ("run", setup.RunNumber));

        // Act
        var card = await SayAsync(harness, CancelPayRunTool.ToolName, ("run", setup.RunNumber));
        var cancelled = JsonElement.Parse(await CallAsync(harness, new CancelPayRunTool(), ("run", setup.RunNumber), ("reason", "Wrong period")));
        var statements = await harness.RunAsync(async services => await services.GetRequiredService<IPayRunService>().ListStatementsAsync(await services.GetRequiredService<IPayRunManager>().FindByIdAsync(setup.RunId)), commit: false);

        // Assert
        var period = $"{new DateOnly(2026, 11, 1):d} to {new DateOnly(2026, 11, 14):d}";

        Assert.Equal($"Cancel pay run {setup.RunNumber} of Contoso for {period}. It can't be opened again.", empty);
        Assert.Equal($"Cancel pay run {setup.RunNumber} of Contoso for {period}, which would pay 1 person $1,500.80 USD net. Nobody is paid by it, and it can't be opened again.", card);
        Assert.Equal("Cancelled", cancelled.GetProperty("run").GetProperty("status").GetString());
        Assert.Empty(statements);
    }

    [Fact]
    public async Task AnInput_IsRemovedByItsId_AndTheRunIsCalculatedAgain()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var setup = await PayRunTests.SetUpAsync(harness);
        var added = JsonElement.Parse(await CallAsync(harness, new AddPayRunInputTool(), ("run", setup.RunNumber), ("person", "Lee Park"), ("payCode", "BONUS"), ("amount", 250)));
        var id = added.GetProperty("input").GetString();

        await PayRunToolsTests.InvokeAsync(harness, new CalculatePayRunTool(), _manager, ("run", setup.RunNumber));

        // Act
        var before = JsonElement.Parse(await CallAsync(harness, new GetPayRunTool(), ("run", setup.RunNumber)));
        var card = await SayAsync(harness, DeletePayRunInputTool.ToolName, ("run", setup.RunNumber), ("input", id));
        var removed = JsonElement.Parse(await CallAsync(harness, new DeletePayRunInputTool(), ("run", setup.RunNumber), ("input", id)));
        var after = JsonElement.Parse(await CallAsync(harness, new GetPayRunTool(), ("run", setup.RunNumber)));
        var again = await CallAsync(harness, new DeletePayRunInputTool(), ("run", setup.RunNumber), ("input", id));

        // Assert
        Assert.Contains(before.GetProperty("inputs").EnumerateArray(), input => input.GetProperty("id").GetString() == id);
        Assert.Equal(1850m, before.GetProperty("totals").GetProperty("gross").GetDecimal());
        Assert.Equal($"Remove Bonus of $250.00 USD for Lee Park from pay run {setup.RunNumber}.", card);
        Assert.Equal("Lee Park", removed.GetProperty("person").GetString());
        Assert.Equal(1600m, after.GetProperty("totals").GetProperty("gross").GetDecimal());
        Assert.Equal($"Nothing was removed: pay run {setup.RunNumber} has no such input. getPayRun lists its inputs with their ids.", again);
    }

    [Fact]
    public async Task APayment_IsStoppedAndPaidAgain_AndTheStatementIsVoided()
    {
        // Arrange
        var (harness, setup, context) = await ApprovedAsync();
        await using var _ = harness;

        await CallAsync(harness, new ProcessPayRunTool(), ("run", setup.RunNumber));

        var run = JsonElement.Parse(await CallAsync(harness, new GetPayRunTool(), ("run", setup.RunNumber)));
        var number = Assert.Single(run.GetProperty("people").EnumerateArray()).GetProperty("statement").GetString();

        // Act
        var shown = JsonElement.Parse(await CallAsync(harness, new GetPayStatementTool(), ("statement", number)));
        var reissueCard = await SayAsync(harness, ReissuePayStatementPaymentTool.ToolName, ("statement", number), ("reason", "Lost in the mail"));
        var unknown = await CallAsync(harness, new ReissuePayStatementPaymentTool(), ("statement", number), ("payment", 2), ("reason", "Lost in the mail"));
        var reissued = JsonElement.Parse(await CallAsync(harness, new ReissuePayStatementPaymentTool(), ("statement", number), ("reason", "Lost in the mail")));
        var checksAfterReissue = context.Checks.Store.Entries.Count;
        var voidCard = await SayAsync(harness, VoidPayStatementTool.ToolName, ("statement", number), ("reason", "Wrong hours"));
        var noReason = await CallAsync(harness, new VoidPayStatementTool(), ("statement", number));
        var voided = JsonElement.Parse(await CallAsync(harness, new VoidPayStatementTool(), ("statement", number), ("reason", "Wrong hours")));
        var again = await CallAsync(harness, new VoidPayStatementTool(), ("statement", number), ("reason", "Wrong hours"));

        // Assert
        var payment = Assert.Single(Assert.Single(shown.GetProperty("statements").EnumerateArray()).GetProperty("payments").EnumerateArray());

        Assert.Equal((1, "Check", true), (payment.GetProperty("payment").GetInt32(), payment.GetProperty("method").GetString(), payment.GetProperty("sent").GetBoolean()));
        Assert.Equal($"Stop the check of $1,500.80 USD to Lee Park on pay statement {number}, and pay it again by check. Reason: Lost in the mail", reissueCard);
        Assert.Equal("Nothing was paid again: the statement has no payment 2. getPayStatement numbers them.", unknown);
        Assert.Equal(1500.80m, reissued.GetProperty("amount").GetDecimal());
        Assert.NotEqual(payment.GetProperty("reference").GetString(), reissued.GetProperty("reference").GetString());
        Assert.Equal(2, checksAfterReissue);
        Assert.Equal($"Void pay statement {number} of Lee Park, paid {new DateOnly(2026, 11, 20):d}: $1,600.00 USD gross, $1,500.80 USD net. Payments that didn't go out yet are stopped. It can't be undone. Reason: Wrong hours", voidCard);
        Assert.StartsWith("Nothing was voided: say why", noReason, StringComparison.Ordinal);
        Assert.Equal(-1500.80m, voided.GetProperty("net").GetDecimal());
        Assert.Empty(voided.GetProperty("problems").EnumerateArray());
        Assert.StartsWith($"Pay statement {number} was not voided:", again, StringComparison.Ordinal);
    }

    [Fact]
    public async Task APreview_ShowsThePay_AndKeepsNothing()
    {
        // Arrange
        await using var harness = await CreateAsync();
        var setup = await PayRunTests.SetUpAsync(harness);

        // Act
        var preview = JsonElement.Parse(await CallAsync(harness, new PreviewPayTool(), ("person", "1001"), ("on", "2026-11-10")));
        var nobody = await CallAsync(harness, new PreviewPayTool(), ("person", "Sam Ito"));
        var badDay = await CallAsync(harness, new PreviewPayTool(), ("person", "1001"), ("on", "tomorrow"));
        var statements = await harness.RunAsync(async services => await services.GetRequiredService<IPayRunService>().ListStatementsAsync(await services.GetRequiredService<IPayRunManager>().FindByIdAsync(setup.RunId)), commit: false);

        // Assert
        Assert.Equal(("Lee Park", "Contoso", "USD"), (preview.GetProperty("person").GetString(), preview.GetProperty("employer").GetString(), preview.GetProperty("currency").GetString()));
        Assert.True(DateOnly.Parse(preview.GetProperty("periodStart").GetString(), System.Globalization.CultureInfo.InvariantCulture) <= new DateOnly(2026, 11, 10));
        Assert.StartsWith("Nobody called 'Sam Ito'", nobody, StringComparison.Ordinal);
        Assert.Equal("Give the day as yyyy-MM-dd.", badDay);
        Assert.Empty(statements);
    }

    private static async Task<(CalendarTestHarness Harness, PayRunTests.Setup Setup, DisbursementsTestContext Context)> ApprovedAsync()
    {
        var context = new DisbursementsTestContext();
        var origin = await context.Checks.BusinessAccountAsync();
        var harness = await CreateAsync(services => PayRunProcessingTests.AddPayments(services, context, deposits: false, checks: true));
        var setup = await PayRunTests.SetUpAsync(harness, employerSetup: employer => employer.FundingBankAccountId = origin.ItemId);

        await PayRunProcessingTests.ApproveAsync(harness, setup);

        return (harness, setup, context);
    }

    private static async Task<(CalendarTestHarness Harness, PayRunTests.Setup Setup, string Statement)> FailedAsync(SwitchablePaymentMethod checks, Action<IServiceCollection> configure = null)
    {
        var harness = await CreateAsync(services =>
        {
            services.AddSingleton<IPayStatementPaymentMethod>(checks);
            configure?.Invoke(services);
        });
        var setup = await PayRunTests.SetUpAsync(harness);

        await PayRunProcessingTests.ApproveAsync(harness, setup);
        await CallAsync(harness, new ProcessPayRunTool(), ("run", setup.RunNumber));

        var run = JsonElement.Parse(await CallAsync(harness, new GetPayRunTool(), ("run", setup.RunNumber)));

        return (harness, setup, Assert.Single(run.GetProperty("people").EnumerateArray()).GetProperty("statement").GetString());
    }

    private static Task<CalendarTestHarness> CreateAsync(Action<IServiceCollection> configure = null)
        => PayRunTests.CreateHarnessAsync(services =>
        {
            var users = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);

            users.Setup(manager => manager.FindByIdAsync("approver")).ReturnsAsync(new User { UserId = "approver", UserName = "Ana Approver" });
            users.Setup(manager => manager.FindByIdAsync("preparer")).ReturnsAsync(new User { UserId = "preparer", UserName = "Pat Preparer" });
            services.AddSingleton(users.Object);
            services.AddScoped<IApproverDirectory, TwoApproversDirectory>();
            configure?.Invoke(services);
        });

    private static Task<string> CallAsync(CalendarTestHarness harness, Microsoft.Extensions.AI.AIFunction tool, params (string Name, object Value)[] arguments)
        => PayRunToolsTests.InvokeAsync(harness, tool, _manager, arguments);

    private static Task<string> SayAsync(CalendarTestHarness harness, string toolName, params (string Name, object Value)[] arguments)
        => PayRunToolsTests.InvokeAsync(harness, new ToolCallSentence<PayRunCallDescriber>(toolName), _manager, arguments);

    // The policy names the approver and the person who prepared the run.
    private sealed class TwoApproversDirectory : IApproverDirectory
    {
        public Task<bool> IsNamedAsync(ApproverRule rule, ApprovalRequest request, ClaimsPrincipal user, CancellationToken cancellationToken = default)
            => Task.FromResult(user?.Identity?.IsAuthenticated == true);

        public Task<IReadOnlyList<string>> GetUserIdsAsync(ApproverRule rule, ApprovalRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<string>>(["approver", "preparer"]);

        public bool DependsOnRequest(ApproverRule rule)
            => false;
    }

    // Pays by check once its printer works.
    private sealed class SwitchablePaymentMethod : IPayStatementPaymentMethod
    {
        public bool Works { get; set; }

        public bool StopsAfterPaying { get; set; }

        public int Paid { get; private set; }

        public NetPayMethod Method => NetPayMethod.Check;

        public Task<PayStatementPaymentResult> PayAsync(PayStatementPaymentContext context, CancellationToken cancellationToken = default)
        {
            var result = new PayStatementPaymentResult();

            if (Works)
            {
                Paid++;

                if (StopsAfterPaying)
                {
                    throw new InvalidOperationException("The site stopped.");
                }

                result.ReferenceId = "check-1";
                result.Reference = "Check 1";
            }
            else
            {
                result.Errors.Add("The printer is out.");
            }

            return Task.FromResult(result);
        }

        public Task<bool> VoidAsync(PayStatementPaymentContext context, string reason, CancellationToken cancellationToken = default)
            => Task.FromResult(true);
    }
}
