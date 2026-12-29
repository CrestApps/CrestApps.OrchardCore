using CrestApps.OrchardCore.Agreements.Core.Services;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Approvals.Services;
using CrestApps.OrchardCore.ExchangeRates.Models;
using CrestApps.OrchardCore.ExchangeRates.Services;
using CrestApps.OrchardCore.Expenses;
using CrestApps.OrchardCore.Expenses.Approvals;
using CrestApps.OrchardCore.Expenses.Billing;
using CrestApps.OrchardCore.Expenses.Core.Services;
using CrestApps.OrchardCore.Expenses.Integrations;
using CrestApps.OrchardCore.Expenses.Models;
using CrestApps.OrchardCore.Expenses.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Expenses;

/// <summary>
/// Expense currency and approval: an expense is converted at the rate of its own day, and a report with an expense
/// outside policy gets one more approval stage, by someone who may approve policy exceptions. An approved expense is a cost
/// of the agreement it was spent under.
/// </summary>
public sealed class ExpenseOutputTests
{
    private const string Employee = "employee-1";

    [Fact]
    public async Task ForeignCurrency_OnExpenseDate()
    {
        await using var harness = await ExpensesTestHarness.CreateAsync(baseCurrency: "USD");
        var hotel = await harness.AddCategoryAsync("Lodging");
        harness.Rates[("EUR", new DateOnly(2026, 11, 3))] = 1.10m;
        harness.Rates[("EUR", new DateOnly(2026, 11, 20))] = 1.25m;

        var report = await harness.CreateReportAsync(Employee);

        Assert.Equal("USD", report.Currency);

        // Entered on the 20th, spent on the 3rd: the 3rd's rate.
        var saved = await harness.AddItemAsync(report.ItemId, Employee, new ExpenseItem { Date = new DateOnly(2026, 11, 3), CategoryId = hotel.ItemId, Merchant = "Hotel Lisboa", Amount = 200m, Currency = "eur" });

        Assert.True(saved.Succeeded, string.Join(" ", saved.Errors));

        var item = Assert.Single(saved.Report.Items);

        Assert.Equal("EUR", item.Currency);
        Assert.Equal(200m, item.Amount);
        Assert.Equal(1.10m, item.ExchangeRate);
        Assert.Equal(220m, item.ConvertedAmount);
        Assert.Equal(220m, saved.Report.Total);

        // A day without a rate is refused rather than guessed.
        var refused = await harness.AddItemAsync(report.ItemId, Employee, new ExpenseItem { Date = new DateOnly(2026, 11, 4), CategoryId = hotel.ItemId, Amount = 90m, Currency = "EUR" });

        Assert.False(refused.Succeeded);
        Assert.Contains(refused.Errors, error => error.Contains("EUR", StringComparison.Ordinal));
        Assert.Single((await harness.FindReportAsync(report.ItemId)).Items);
    }

    [Theory]
    [InlineData("GBP")]
    [InlineData("JPY")]
    [InlineData(null)]
    public async Task PerDiem_IsInTheBaseCurrency_WhateverCurrencyWasPicked(string picked)
    {
        // Arrange: an allowance of 60 dollars a day; a pound is worth 1.30 dollars and a yen 0.0065.
        await using var harness = await ExpensesTestHarness.CreateAsync(baseCurrency: "USD");
        var perDiem = await harness.AddCategoryAsync("Per diem", category =>
        {
            category.Kind = ExpenseCategoryKind.PerDiem;
            category.DailyAllowance = 60m;
        });
        harness.Rates[("GBP", new DateOnly(2026, 11, 3))] = 1.30m;
        harness.Rates[("JPY", new DateOnly(2026, 11, 3))] = 0.0065m;
        var report = await harness.CreateReportAsync(Employee);

        // Act: three days.
        var saved = await harness.AddItemAsync(report.ItemId, Employee, new ExpenseItem { Date = new DateOnly(2026, 11, 3), CategoryId = perDiem.ItemId, Quantity = 3m, Currency = picked });

        // Assert
        Assert.True(saved.Succeeded, string.Join(" ", saved.Errors));

        var item = Assert.Single(saved.Report.Items);

        Assert.Equal((180m, "USD", 180m), (item.Amount, item.Currency, item.ConvertedAmount));
    }

    [Fact]
    public async Task PolicyException_AddsApprovalStage()
    {
        await using var harness = await ExpensesTestHarness.CreateAsync();
        var meals = await harness.AddCategoryAsync("Meals");
        await harness.AddPolicyAsync("Meals limit", policy => policy.LimitPerItem = 50m);

        var within = await SubmittedAsync(harness, meals, 30m, null);
        var outside = await SubmittedAsync(harness, meals, 80m, "Client dinner.");

        var plain = await RequestingAsync(harness, within);
        var exception = await RequestingAsync(harness, outside);

        Assert.Empty(plain.Errors);
        Assert.Empty(plain.Request.Stages);
        Assert.Contains(Employee, plain.Request.SubjectUserIds);

        Assert.Empty(exception.Errors);
        Assert.Equal(2, exception.Request.Stages.Count);
        Assert.Equal(ApproverRuleKinds.Role, exception.Request.Stages[0].Approvers.Single().Kind);
        var last = exception.Request.Stages[^1];
        var rule = Assert.Single(last.Approvers);
        Assert.Equal(ApproverRuleKinds.Permission, rule.Kind);
        Assert.Equal(ExpensesPermissions.ApproveExpensePolicyExceptions.Name, rule.Value);

        // A draft is never put up for approval.
        var draft = await harness.CreateReportAsync(Employee, "Draft");
        Assert.NotEmpty((await RequestingAsync(harness, draft)).Errors);
    }

    [Fact]
    public async Task ApprovedExpenses_AreACostOfTheirAgreement_Once()
    {
        // Arrange: a report approved in dollars with an expense of the agreement in its euros, one of its project, one of
        // the project under another agreement, one that was rejected and one of October; and a report not approved yet.
        await using var harness = await ExpensesTestHarness.CreateAsync(configureServices: services => services.AddSingleton(Projects("project-1", "agr")));
        await StoreAsync(harness, ExpenseReportStatus.Approved,
            Item("own", 10, 100m, "EUR", 110m, agreementId: "agr", projectId: "project-1"),
            Item("project", 11, 40m, "USD", 40m, projectId: "project-1"),
            Item("other", 12, 70m, "USD", 70m, agreementId: "another", projectId: "project-1"),
            Item("rejected", 13, 5m, "USD", 5m, agreementId: "agr", status: ExpenseItemStatus.Rejected),
            Item("october", 13, 6m, "USD", 6m, agreementId: "agr", month: 10));
        await StoreAsync(harness, ExpenseReportStatus.Submitted, Item("submitted", 14, 7m, "USD", 7m, agreementId: "agr"));
        var input = new AgreementProfitabilityInput { Currency = "EUR", PeriodStart = new DateOnly(2026, 11, 1), PeriodEnd = new DateOnly(2026, 11, 30) };

        // Act
        await harness.InScopeAsync(async services =>
        {
            await new ExpenseAgreementProfitabilitySource(services.GetRequiredService<ExpenseReportStore>(), services)
                .ContributeAsync(new Agreement { ItemId = "agr", AccountId = "account-1", Currency = "EUR" }, input, TestContext.Current.CancellationToken);

            return true;
        });

        // Assert: each in the agreement's currency when it was spent in it, else in the report's.
        Assert.Equal(
            [new ProfitabilityExpense(new DateOnly(2026, 11, 10), 100m, "EUR"), new ProfitabilityExpense(new DateOnly(2026, 11, 11), 40m, "USD")],
            input.Expenses);
    }

    [Theory]
    [InlineData(ProjectBillingMethod.TimeAndMaterials, 1)]
    [InlineData(ProjectBillingMethod.FixedPrice, 0)]
    [InlineData(ProjectBillingMethod.NonBillable, 0)]
    public async Task ProjectExpense_BilledOnlyWhenTheProjectIsBilledByTimeAndMaterials(ProjectBillingMethod method, int expected)
    {
        // Arrange
        var projects = new Mock<IProjectService>();
        projects.Setup(service => service.FindAsync("project-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Project { ItemId = "project-1", AccountId = "account-1", BillingMethod = method });

        var items = new Mock<IBillableItemManager>();
        items.Setup(manager => manager.NewAsync(It.IsAny<System.Text.Json.Nodes.JsonNode>(), It.IsAny<CancellationToken>())).ReturnsAsync(new BillableItem());

        await using var harness = await ExpensesTestHarness.CreateAsync(configureServices: services => services.AddSingleton(projects.Object));

        var report = new ExpenseReport
        {
            ItemId = "report-1",
            Status = ExpenseReportStatus.Approved,
            Currency = "USD",
            Items = [new ExpenseItem { Id = "taxi", Date = new DateOnly(2026, 11, 16), Amount = 22m, Currency = "USD", ConvertedAmount = 22m, Billable = true, ProjectId = "project-1", Status = ExpenseItemStatus.Approved }],
        };

        // Act
        var billed = await harness.InScopeAsync(services => ActivatorUtilities.CreateInstance<ExpenseBiller>(services, items.Object).BillAsync(report, TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(expected, billed.Count);
    }

    private static IProjectService Projects(string projectId, string agreementId)
    {
        var projects = new Mock<IProjectService>();
        IReadOnlyList<Project> listed = [new Project { ItemId = projectId, AgreementId = agreementId }, new Project { ItemId = "unrelated" }];

        projects.Setup(service => service.ListAsync(It.IsAny<ProjectScope>(), It.Is<ProjectListQuery>(query => query.AccountId == "account-1" && query.Skip == 0), It.IsAny<CancellationToken>()))
            .ReturnsAsync((listed, 2));

        return projects.Object;
    }

    private static ExpenseItem Item(string id, int day, decimal amount, string currency, decimal converted, string agreementId = null, string projectId = null, ExpenseItemStatus status = ExpenseItemStatus.Approved, int month = 11)
        => new() { Id = id, Date = new DateOnly(2026, month, day), Amount = amount, Currency = currency, ConvertedAmount = converted, AgreementId = agreementId, ProjectId = projectId, Status = status };

    [Theory]
    [InlineData("USD", 1000)]
    [InlineData("EUR", 900)]
    [InlineData("CHF", null)]
    public async Task Reimbursement_IsPaidInTheEmployersCurrency(string employerCurrency, int? expected)
    {
        // Arrange: an approved report of 1,000 dollars; a dollar was worth 0.90 euros the day it was approved, and no rate
        // to francs is known.
        var approvedOn = new DateOnly(2026, 11, 30);
        var staff = new Mock<IStaffMemberManager>();
        staff.Setup(manager => manager.GetByUserIdsAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StaffMember { ItemId = "staff-1", UserId = Employee, DisplayName = "Ana" }]);
        var codes = new Mock<IPayCodeManager>();
        codes.Setup(manager => manager.GetAllAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new PayCode { ItemId = "code-1", Kind = PayCodeKinds.Reimbursement, Enabled = true }]);
        var employers = new Mock<IEmployerManager>();
        employers.Setup(manager => manager.FindByIdAsync("employer-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Employer { ItemId = "employer-1", Currency = employerCurrency });
        var clock = new Mock<ILocalClock>();
        clock.Setup(service => service.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).ReturnsAsync((DateTimeOffset value) => value);

        var rates = new Mock<IExchangeRateService>();
        rates.Setup(service => service.GetRateAsync("USD", "EUR", approvedOn, It.IsAny<CancellationToken>())).ReturnsAsync(new ExchangeRateQuote(0.90m, approvedOn, "Test"));

        await using var harness = await ExpensesTestHarness.CreateAsync(configureServices: services => services
            .AddSingleton(staff.Object)
            .AddSingleton(codes.Object)
            .AddSingleton(employers.Object)
            .AddSingleton(Mock.Of<IPayrollEmployeeDirectory>())
            .AddSingleton(rates.Object)
            .AddSingleton(clock.Object)
            .AddScoped<IPayInputSource, ExpenseReimbursementPayInputSource>());
        await harness.InScopeAsync(async services =>
        {
            await services.GetRequiredService<ExpenseReportStore>().CreateAsync(new ExpenseReport
            {
                ItemId = "report-1",
                Number = "EXP-1",
                UserId = Employee,
                Currency = "USD",
                Status = ExpenseReportStatus.Approved,
                DecidedUtc = approvedOn.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc),
                Items = [new ExpenseItem { Id = "flight", Amount = 1000m, Currency = "USD", ConvertedAmount = 1000m, Status = ExpenseItemStatus.Approved }],
            }, TestContext.Current.CancellationToken);

            return true;
        });

        // Act
        var inputs = await harness.InScopeAsync(services => services.GetRequiredService<IPayInputSource>().GetInputsAsync(new PayInputQuery { EmployerId = "employer-1", StaffMemberIds = ["staff-1"] }, TestContext.Current.CancellationToken));

        // Assert: without a rate the report waits instead of being paid at the wrong amount.
        Assert.Equal((decimal?)expected, inputs.SingleOrDefault()?.Amount);
    }

    private static Task<bool> StoreAsync(ExpensesTestHarness harness, ExpenseReportStatus status, params ExpenseItem[] items)
        => harness.InScopeAsync(async services =>
        {
            await services.GetRequiredService<ExpenseReportStore>().CreateAsync(new ExpenseReport
            {
                ItemId = global::OrchardCore.IdGenerator.GenerateId(),
                UserId = Employee,
                Title = "Trip",
                Currency = "USD",
                Status = status,
                Items = [.. items],
            }, TestContext.Current.CancellationToken);

            return true;
        });

    private static async Task<ExpenseReport> SubmittedAsync(ExpensesTestHarness harness, ExpenseCategory category, decimal amount, string justification)
    {
        var report = await harness.CreateReportAsync(Employee);

        Assert.True((await harness.AddItemAsync(report.ItemId, Employee, new ExpenseItem { Date = new DateOnly(2026, 11, 10), CategoryId = category.ItemId, Amount = amount, Currency = "USD", Justification = justification })).Succeeded);

        var submitted = await harness.RunAsync(service => service.SubmitAsync(report.ItemId, ExpensesTestHarness.User(Employee), TestContext.Current.CancellationToken));

        Assert.True(submitted.Succeeded, string.Join(" ", submitted.Errors));

        return submitted.Report;
    }

    private static Task<ApprovalRequestingContext> RequestingAsync(ExpensesTestHarness harness, ExpenseReport report)
        => harness.InScopeAsync(async services =>
        {
            var handler = ActivatorUtilities.CreateInstance<ExpenseReportApprovalTypeHandler>(services);
            var context = new ApprovalRequestingContext
            {
                Submission = new ApprovalSubmission { SubjectKind = ExpensesConstants.ApprovalTypes.ExpenseReport, SubjectId = report.ItemId },
                Request = new ApprovalRequest
                {
                    SubjectKind = ExpensesConstants.ApprovalTypes.ExpenseReport,
                    SubjectId = report.ItemId,
                    Approvers = [new ApproverRule { Kind = ApproverRuleKinds.Role, Value = "Finance" }],
                },
            };

            await handler.RequestingAsync(context, TestContext.Current.CancellationToken);

            return context;
        });
}
