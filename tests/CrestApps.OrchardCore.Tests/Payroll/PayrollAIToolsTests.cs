using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Payroll;
using CrestApps.OrchardCore.Payroll.AI;
using CrestApps.OrchardCore.Payroll.Core.Services;
using CrestApps.OrchardCore.Payroll.Models;
using CrestApps.OrchardCore.Payroll.Services;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Tests.Disbursements;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Payroll;

/// <summary>
/// The Payroll AI tools: a person's own statement explained with what changed since their pay before it, and a pay run
/// compared with the run before it, each refused without the permission of the page it mirrors or without a password
/// confirmed in the last minutes, and never with a tax id or an account number.
/// </summary>
public sealed class PayrollAIToolsTests
{
    [Fact]
    public void AssignedRate_ChangesOnlyTheRequestedTaxAndEffectiveDate()
    {
        var employer = new Employer();
        var first = new DateOnly(2026, 1, 1);
        var second = first.AddMonths(1);
        SetEmployerTaxRateTool.SetRate(employer, "A", first, 3);
        SetEmployerTaxRateTool.SetRate(employer, "B", first, 2);
        SetEmployerTaxRateTool.SetRate(employer, "A", second, 5);
        SetEmployerTaxRateTool.SetRate(employer, "a", second, 4);

        Assert.Equal(2, employer.TaxValues.Count);
        Assert.Equal([(first, 3m), (second, 4m)], employer.TaxValues[0].Rates.Select(r => (r.EffectiveFrom, r.Rate)));
        Assert.Equal(2m, Assert.Single(employer.TaxValues[1].Rates).Rate);
    }

    [Fact]
    public void Comparison_SumsEachKindOfLine_LeavesOutReversals_AndPutsTheLargestChangeFirst()
    {
        var codes = new Dictionary<string, PayCode>(StringComparer.Ordinal)
        {
            ["reg"] = new PayCode { ItemId = "reg", Code = "REG" },
            ["bonus"] = new PayCode { ItemId = "bonus", Code = "BONUS" },
        };
        var before = new PayStatement
        {
            Lines =
            [
                new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "reg", Description = "Regular", Amount = 1600 },
                new PayStatementLine { Type = PayLineType.Tax, TaxCode = "US-SS", Description = "Social Security", Amount = 99.20m },
                new PayStatementLine { Type = PayLineType.Tax, TaxCode = "US-SS", Description = "Social Security", Payer = PayLinePayer.Employer, Amount = 99.20m },
            ],
        };
        var now = new PayStatement
        {
            Lines =
            [
                new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "reg", Description = "Regular", Amount = 1800 },
                new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "bonus", Description = "Bonus", Amount = 500 },
                new PayStatementLine { Type = PayLineType.Tax, TaxCode = "US-SS", Description = "Social Security", Amount = 142.60m },
                new PayStatementLine { Type = PayLineType.Tax, TaxCode = "US-SS", Description = "Social Security", Payer = PayLinePayer.Employer, Amount = 99.20m },
            ],
        };
        var reversal = new PayStatement { VoidOf = "x", Lines = [new PayStatementLine { Type = PayLineType.Earning, PayCodeId = "reg", Amount = -1800 }] };

        var changes = PayStatementComparison.Compare([now, reversal], [before], codes);

        Assert.Equal([("BONUS", 0m, 500m), ("REG", 1600m, 1800m), ("US-SS", 99.20m, 142.60m)], changes.Select(change => (change.Key, change.Previous, change.Current)));
        Assert.False(PayStatementComparison.Counts(reversal));
    }

    [Fact]
    public async Task Tools_ExplainOwnPayAndTheRunsChange_OnlyWithThePagesPermission()
    {
        var context = new DisbursementsTestContext();
        var origin = await context.Checks.BusinessAccountAsync();
        await using var harness = await PayRunTests.CreateHarnessAsync(services => PayRunProcessingTests.AddPayments(services, context, deposits: false, checks: true));
        var setup = await PayRunTests.SetUpAsync(harness, employerSetup: employer => employer.FundingBankAccountId = origin.ItemId);

        await harness.RunAsync(async services =>
        {
            var staff = services.GetRequiredService<IStaffMemberManager>();
            var member = await staff.FindByIdAsync(setup.StaffMemberId);

            member.UserId = "lee-user";
            await staff.UpdateAsync(member);
        });
        await PayRunProcessingTests.ApproveAsync(harness, setup);
        await harness.RunAsync(async services => Assert.True((await services.GetRequiredService<IPayRunService>().ProcessAsync(await services.GetRequiredService<IPayRunManager>().FindByIdAsync(setup.RunId), CalendarTestHarness.User("processor", PayrollPermissions.ProcessPayRuns.Name))).Succeeded));

        // The next period: 90 hours instead of 80, calculated and not yet approved.
        var preparer = CalendarTestHarness.User("preparer", PayrollPermissions.PreparePayRuns.Name);
        var nextNumber = await harness.RunAsync(async services =>
        {
            var runs = services.GetRequiredService<IPayRunManager>();
            var first = await runs.FindByIdAsync(setup.RunId);
            var run = await runs.NewAsync();

            run.EmployerId = first.EmployerId;
            run.PayScheduleId = first.PayScheduleId;
            run.PeriodStart = new DateOnly(2026, 11, 15);
            run.PeriodEnd = new DateOnly(2026, 11, 28);
            run.PayDate = new DateOnly(2026, 12, 4);
            await runs.CreateAsync(run);

            var inputs = services.GetRequiredService<IPayRunInputManager>();
            var hours = await inputs.NewAsync();

            hours.RunId = run.ItemId;
            hours.StaffMemberId = setup.StaffMemberId;
            hours.PayCodeId = (await services.GetRequiredService<IPayCodeManager>().FindByCodeAsync("REG")).ItemId;
            hours.Hours = 90;
            await inputs.CreateAsync(hours);

            return run.ItemId;
        });
        await harness.RunAsync(async services => Assert.True((await services.GetRequiredService<IPayRunService>().CalculateAsync(await services.GetRequiredService<IPayRunManager>().FindByIdAsync(nextNumber), preparer)).Succeeded));

        var lee = CalendarTestHarness.User("lee-user", PayrollPermissions.ViewOwnPay.Name);
        var noPermission = CalendarTestHarness.User("lee-user");
        var notStaff = CalendarTestHarness.User("nobody-user", PayrollPermissions.ViewOwnPay.Name);
        var viewer = CalendarTestHarness.User("viewer", PayrollPermissionTemplates.For(PayrollPermissions.ViewPayRuns, setup.EmployerId).Name);
        var stranger = CalendarTestHarness.User("stranger", PayrollPermissionTemplates.For(PayrollPermissions.ViewPayRuns, "fabrikam").Name);

        var (own, refused, unlinked, changes, hidden, first, missing) = await harness.RunAsync(async services =>
        {
            var runs = services.GetRequiredService<IPayRunManager>();
            var number = (await runs.FindByIdAsync(nextNumber)).Number;

            return (
                await InvokeAsync(new MyPayStatementTool(), services, lee),
                await InvokeAsync(new MyPayStatementTool(), services, noPermission),
                await InvokeAsync(new MyPayStatementTool(), services, notStaff),
                await InvokeAsync(new PayRunChangesTool(), services, viewer, ("run", number)),
                await InvokeAsync(new PayRunChangesTool(), services, stranger, ("run", number)),
                await InvokeAsync(new PayRunChangesTool(), services, viewer, ("run", setup.RunNumber)),
                await InvokeAsync(new PayRunChangesTool(), services, viewer));
        }, commit: false);

        await harness.RunAsync(async services =>
        {
            var visible = JsonElement.Parse(await InvokeAsync(new ListPayRunsTool(), services, viewer));
            Assert.Contains(visible.GetProperty("runs").EnumerateArray(), run => run.GetProperty("id").GetString() == setup.RunId);

            // Someone who may view every employer's runs names no employer, and sees them too.
            var all = JsonElement.Parse(await InvokeAsync(new ListPayRunsTool(), services, CalendarTestHarness.User("accountant", PayrollPermissions.ViewPayRuns.Name)));
            Assert.Contains(all.GetProperty("runs").EnumerateArray(), run => run.GetProperty("id").GetString() == setup.RunId);

            var run = JsonElement.Parse(await InvokeAsync(new GetPayRunTool(), services, viewer, ("runId", setup.RunId)));
            var statement = Assert.Single(run.GetProperty("statements").EnumerateArray());
            var statementId = statement.GetProperty("id").GetString();
            var detail = await InvokeAsync(new GetPayStatementTool(), services, viewer, ("statementId", statementId));

            Assert.Equal(1500.80m, JsonElement.Parse(detail).GetProperty("net").GetDecimal());
            Assert.DoesNotContain("123456789", detail, StringComparison.Ordinal);
            Assert.DoesNotContain("6789", detail, StringComparison.Ordinal);

            foreach (var tool in new AIFunction[] { new GetPayRunTool(), new CalculatePayRunTool(), new SubmitPayRunTool(), new ProcessPayRunTool(), new CancelPayRunTool() })
            {
                Assert.StartsWith("No accessible", await InvokeAsync(tool, services, stranger, ("runId", setup.RunId)), StringComparison.Ordinal);
                Assert.StartsWith("Pay is private", await InvokeAsync(tool, new UserServices(services, viewer, confirmed: false)), StringComparison.Ordinal);
            }

            foreach (var tool in new AIFunction[] { new GetPayStatementTool(), new VoidPayStatementTool(), new ReissuePayStatementPaymentTool() })
            {
                Assert.StartsWith("No accessible", await InvokeAsync(tool, services, stranger, ("statementId", statementId)), StringComparison.Ordinal);
                Assert.StartsWith("Pay is private", await InvokeAsync(tool, new UserServices(services, viewer, confirmed: false)), StringComparison.Ordinal);
            }
        }, commit: false);

        // Lee's own statement: the lines and how it was paid, never the tax id.
        using (var document = JsonDocument.Parse(own))
        {
            var root = document.RootElement;

            Assert.Equal((1600m, 1500.80m), (root.GetProperty("gross").GetDecimal(), root.GetProperty("net").GetDecimal()));
            Assert.Equal("Check", root.GetProperty("payments")[0].GetProperty("method").GetString());
            Assert.Contains(root.GetProperty("lines").EnumerateArray(), line => line.GetProperty("code").GetString() == "REG" && line.GetProperty("amount").GetDecimal() == 1600m);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("previous").ValueKind);
        }

        Assert.DoesNotContain("123456789", own, StringComparison.Ordinal);
        Assert.DoesNotContain("6789", own, StringComparison.Ordinal);
        Assert.Equal("You may not see pay statements.", refused);
        Assert.Contains("isn't linked to a staff member", unlinked, StringComparison.Ordinal);

        await harness.RunAsync(async services =>
        {
            var list = new ListMyPayStatementsTool();
            var result = await InvokeAsync(list, services, lee);
            using var document = JsonDocument.Parse(result);
            var statements = document.RootElement.GetProperty("statements").EnumerateArray();

            Assert.Contains(statements, item => item.GetProperty("net").GetDecimal() == 1500.80m);
            Assert.DoesNotContain("123456789", result, StringComparison.Ordinal);

            foreach (var tool in new AIFunction[] { list, new ListMyTaxFormsTool(), new ReviewMyPayStatementTool() })
            {
                Assert.StartsWith("You may not", await InvokeAsync(tool, services, noPermission), StringComparison.Ordinal);
                Assert.Contains("isn't linked", await InvokeAsync(tool, services, notStaff), StringComparison.Ordinal);
                Assert.StartsWith("Pay is private", await InvokeAsync(tool, new UserServices(services, lee, confirmed: false)), StringComparison.Ordinal);
            }

            foreach (var tool in new AIFunction[] { new SetEmployerTaxRateTool(), new SavePayProfileTool(), new DeletePayProfileTool(), new ReleaseGarnishmentTool(), new RetryGarnishmentPaymentTool() })
            {
                Assert.StartsWith("Pay is private", await InvokeAsync(tool, new UserServices(services, lee, confirmed: false)), StringComparison.Ordinal);
                var refused = await InvokeAsync(tool, services, viewer, ("taxId", "PRIVATE-CANARY"));
                Assert.StartsWith("Use only the listed fields", refused, StringComparison.Ordinal);
                Assert.DoesNotContain("PRIVATE-CANARY", refused, StringComparison.Ordinal);
            }

            var profile = Assert.Single(await services.GetRequiredService<IPayProfileManager>().ListByEmployersAsync([setup.EmployerId], TestContext.Current.CancellationToken));
            Assert.Equal("Profile unavailable.", await InvokeAsync(new DeletePayProfileTool(), services, viewer, ("profileId", profile.ItemId)));

            Assert.StartsWith("Nothing was recorded", await InvokeAsync(new ReviewMyPayStatementTool(), services, lee), StringComparison.Ordinal);
        }, commit: false);

        // The new run against the paid one: 10 more hours at 20.00.
        using (var document = JsonDocument.Parse(changes))
        {
            var root = document.RootElement;
            var person = root.GetProperty("netChanged")[0];

            Assert.Equal(200m, root.GetProperty("change").GetProperty("gross").GetDecimal());
            Assert.Equal("Lee Park", person.GetProperty("name").GetString());
            Assert.Equal(("REG", 200m), (person.GetProperty("lines")[0].GetProperty("code").GetString(), person.GetProperty("lines")[0].GetProperty("change").GetDecimal()));
            Assert.Empty(root.GetProperty("joined").EnumerateArray());
        }

        Assert.StartsWith("There's no pay run numbered", hidden, StringComparison.Ordinal);
        Assert.Contains("nothing to compare it with", first, StringComparison.Ordinal);
        Assert.Equal("Say which pay run, by its number.", missing);

        // Pay is private: without a password confirmed in the last minutes, neither tool shows any, and both give the
        // link that asks for it and comes back to the page the chat runs on.
        var (ownUnconfirmed, changesUnconfirmed) = await harness.RunAsync(async services =>
        {
            var number = (await services.GetRequiredService<IPayRunManager>().FindByIdAsync(nextNumber)).Number;

            return (
                await InvokeAsync(new MyPayStatementTool(), new UserServices(services, lee, confirmed: false, referrer: "http://localhost/Admin/my-pay")),
                await InvokeAsync(new PayRunChangesTool(), new UserServices(services, viewer, confirmed: false), ("run", number)));
        }, commit: false);

        Assert.StartsWith("Pay is private", ownUnconfirmed, StringComparison.Ordinal);
        Assert.Contains("/confirm?returnUrl=/Admin/my-pay", ownUnconfirmed, StringComparison.Ordinal);
        Assert.DoesNotContain("1500.8", ownUnconfirmed, StringComparison.Ordinal);
        Assert.StartsWith("Pay is private", changesUnconfirmed, StringComparison.Ordinal);
        Assert.DoesNotContain("Lee Park", changesUnconfirmed, StringComparison.Ordinal);
    }

    [Fact]
    public async Task GetPayProfile_ShowsGarnishmentOrders_OnlyWithTheGarnishmentPagesPermission()
    {
        // Arrange
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddGarnishmentsCore());
        var setup = await PayRunTests.SetUpAsync(harness);
        var profileId = await harness.RunAsync(async services =>
        {
            await services.GetRequiredService<GarnishmentPayCodeSeeder>().SeedAsync();

            var profile = Assert.Single(await services.GetRequiredService<IPayProfileManager>().ListByEmployersAsync([setup.EmployerId], TestContext.Current.CancellationToken));
            var manager = services.GetRequiredService<IGarnishmentOrderManager>();
            var order = await manager.NewAsync();

            order.ProfileId = profile.ItemId;
            order.Type = GarnishmentType.Support;
            order.PayCodeId = (await services.GetRequiredService<IPayCodeManager>().FindByCodeAsync(GarnishmentPayCodeSeeder.Code)).ItemId;
            order.Amount = 400;
            order.StartDate = new DateOnly(2026, 1, 1);
            order.PayeeName = "State disbursement unit";
            await manager.CreateAsync(order);

            return profile.ItemId;
        });
        var view = PayrollPermissionTemplates.For(PayrollPermissions.ViewPayProfiles, setup.EmployerId).Name;
        var viewer = CalendarTestHarness.User("viewer", view);
        var manager = CalendarTestHarness.User("manager", view, PayrollPermissionTemplates.For(PayrollPermissions.ManageGarnishments, setup.EmployerId).Name);

        // Act
        var (hidden, shown) = await harness.RunAsync(async services => (
            JsonElement.Parse(await InvokeAsync(new GetPayProfileTool(), services, viewer, ("profileId", profileId))),
            JsonElement.Parse(await InvokeAsync(new GetPayProfileTool(), services, manager, ("profileId", profileId)))), commit: false);

        // Assert
        Assert.Equal(profileId, hidden.GetProperty("profile").GetProperty("id").GetString());
        Assert.Equal(JsonValueKind.Null, hidden.GetProperty("garnishments").ValueKind);
        Assert.Contains("ManageGarnishments", hidden.GetProperty("garnishmentsNote").GetString(), StringComparison.Ordinal);
        Assert.Equal(("Support", 400m), (
            Assert.Single(shown.GetProperty("garnishments").EnumerateArray()).GetProperty("type").GetString(),
            shown.GetProperty("garnishments")[0].GetProperty("amount").GetDecimal()));
        Assert.Equal(JsonValueKind.Null, shown.GetProperty("garnishmentsNote").ValueKind);
    }

    [Fact]
    public async Task ReleaseGarnishment_RefusedRelease_IsNotSavedByALaterChangeInTheSameMessage()
    {
        // Arrange: an order that starts after today can't end today.
        await using var harness = await PayRunTests.CreateHarnessAsync(services => services.AddGarnishmentsCore());
        var setup = await PayRunTests.SetUpAsync(harness);
        var orderId = await harness.RunAsync(async services =>
        {
            await services.GetRequiredService<GarnishmentPayCodeSeeder>().SeedAsync();

            var manager = services.GetRequiredService<IGarnishmentOrderManager>();
            var order = await manager.NewAsync();

            order.ProfileId = (await services.GetRequiredService<IPayProfileManager>().ListByEmployersAsync([setup.EmployerId])).Single().ItemId;
            order.Type = GarnishmentType.Creditor;
            order.PayCodeId = (await services.GetRequiredService<IPayCodeManager>().FindByCodeAsync(GarnishmentPayCodeSeeder.Code)).ItemId;
            order.Amount = 150;
            order.StartDate = new DateOnly(2030, 1, 1);
            order.PayeeName = "Fabrikam Collections";
            order.PaymentMethod = GarnishmentPaymentMethod.Outside;
            await manager.CreateAsync(order);

            return order.ItemId;
        });
        var payroll = CalendarTestHarness.User("payroll", PayrollPermissions.ManageGarnishments.Name);

        // Act: both changes run in one scope, as the tool calls of one chat message do.
        var answer = await harness.RunAsync(async services =>
        {
            var refused = await InvokeAsync(new ReleaseGarnishmentTool(), services, payroll, ("orderId", orderId));
            var manager = services.GetRequiredService<IGarnishmentOrderManager>();
            var order = await manager.FindByIdAsync(orderId, TestContext.Current.CancellationToken);

            order.Agency = "County Court";
            await manager.UpdateAsync(order, cancellationToken: TestContext.Current.CancellationToken);

            return refused;
        });
        var stored = await harness.RunAsync(services => services.GetRequiredService<IGarnishmentOrderManager>().FindByIdAsync(orderId, TestContext.Current.CancellationToken).AsTask(), commit: false);

        // Assert
        Assert.Equal("The order cannot be released. Review the order on its payroll page.", answer);
        Assert.Equal(("County Court", GarnishmentStatus.Active, null), (stored.Agency, stored.Status, stored.EndDate));
    }

    private static Task<string> InvokeAsync(AIFunction tool, IServiceProvider services, ClaimsPrincipal user, params (string Name, object Value)[] arguments)
        => InvokeAsync(tool, new UserServices(services, user), arguments);

    private static async Task<string> InvokeAsync(AIFunction tool, UserServices services, params (string Name, object Value)[] arguments)
    {
        var values = arguments.ToDictionary(argument => argument.Name, argument => argument.Value);
        var result = await tool.InvokeAsync(new AIFunctionArguments(values) { Services = services }, TestContext.Current.CancellationToken);

        return result?.ToString();
    }

    // The scope's services, with the signed-in user the tools read and their password confirmation (confirmed unless the
    // test says otherwise). The referrer is the page the chat runs on.
    private sealed class UserServices : IServiceProvider
    {
        private readonly IServiceProvider _services;
        private readonly HttpContextAccessor _accessor;
        private readonly PasswordConfirmationDouble _confirmation;

        public UserServices(IServiceProvider services, ClaimsPrincipal user, bool confirmed = true, string referrer = null)
        {
            _services = services;
            _confirmation = new PasswordConfirmationDouble { Confirmed = confirmed };

            var httpContext = new DefaultHttpContext { User = user, RequestServices = this };

            httpContext.Request.Host = new HostString("localhost");

            if (referrer is not null)
            {
                httpContext.Request.Headers.Referer = referrer;
            }

            _accessor = new HttpContextAccessor { HttpContext = httpContext };
        }

        public object GetService(Type serviceType)
            => serviceType == typeof(IHttpContextAccessor) ? _accessor
                : serviceType == typeof(CrestApps.OrchardCore.Users.IPasswordConfirmation) ? _confirmation
                : _services.GetService(serviceType);
    }
}
