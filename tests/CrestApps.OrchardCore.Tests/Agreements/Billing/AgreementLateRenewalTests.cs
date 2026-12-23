using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Encodings.Web;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Agreements.Workflows;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;
using static CrestApps.OrchardCore.Tests.Agreements.Billing.AgreementBillingKit;

namespace CrestApps.OrchardCore.Tests.Agreements.Billing;

/// <summary>
/// A renewal that is made late, because the site was down or the agreement was suspended over its end: it starts in the
/// past and is charged automatically, and nobody is signed in when the hourly task makes it.
/// </summary>
public sealed class AgreementLateRenewalTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(12)]
    public async Task TheHourlyTask_RenewsAnAgreementThatEndedDaysAgo_AndTheCustomerIsCharged(int day)
    {
        // Arrange (a background task has a request of nobody)
        await using var kit = await AgreementChangePermissionTests.CreateKitAsync(() => false, isUser: true);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(EndsInNovember);
        kit.Now = new DateTime(2026, 12, day, 12, 0, 0, DateTimeKind.Utc);

        // Act
        await kit.RunLifecycleAsync();
        var ended = await kit.FindAgreementAsync(agreement.ItemId);
        await kit.SyncAsync(ended.RenewedById ?? agreement.ItemId);

        // Assert
        Assert.Equal(AgreementStatus.Renewed, ended.Status);
        var renewal = await kit.FindAgreementAsync(ended.RenewedById);
        Assert.Equal((AgreementStatus.Active, new DateOnly(2026, 12, 1), 330m), (renewal.Status, renewal.StartDate, renewal.Additions[0].UnitPrice));
        Assert.Equal([300m, 330m], (await kit.InvoicesAsync()).Select(invoice => invoice.Totals.Total).Order());
        Assert.Equal(["card-1", "card-1"], kit.Harness.ChargedCards);
    }

    // It ended while it was suspended, so it is renewed once it is resumed. The days it was off are no more billed after its
    // end than before.
    [Fact]
    public async Task AnAgreementSuspendedOverItsEnd_IsRenewedOnceItIsResumed_WithoutTheDaysItWasOff()
    {
        // Arrange
        await using var kit = await AgreementChangePermissionTests.CreateKitAsync(() => false, isUser: true);
        kit.SetCard(true);
        var agreement = await kit.CreateAgreementAsync(EndsInNovember);
        kit.Now = new DateTime(2026, 11, 20, 12, 0, 0, DateTimeKind.Utc);
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Suspend);
        kit.Now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        await kit.ApplyAsync(agreement.ItemId, AgreementAction.Resume);

        // Act
        await kit.RunLifecycleAsync();
        var ended = await kit.FindAgreementAsync(agreement.ItemId);
        await kit.SyncAsync(ended.RenewedById ?? agreement.ItemId);

        // Assert (22 of December's 31 days)
        Assert.Equal(AgreementStatus.Renewed, ended.Status);
        Assert.Equal(234.19m, (await kit.InvoicesAsync()).Max(invoice => invoice.IssueDate == new DateOnly(2026, 12, 10) ? invoice.Totals.Total : 0));
    }

    [Theory]
    [InlineData(false, "Done")]
    [InlineData(true, "Failed")]
    public async Task AWorkflow_ActsForTheSite_UnlessSomeoneIsSignedIn(bool isSignedIn, string expected)
    {
        // Arrange
        await using var kit = await AgreementChangePermissionTests.CreateKitAsync(() => false, isUser: true, isSignedIn ? new ClaimsPrincipal(new ClaimsIdentity("Test")) : null);
        var agreement = await kit.CreateAgreementAsync(item =>
        {
            EndsInNovember(item);
            item.RenewalPolicy = null;
        });
        kit.Now = new DateTime(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);
        await kit.RunLifecycleAsync();
        var expressions = new Mock<IWorkflowExpressionEvaluator>();
        expressions.Setup(evaluator => evaluator.EvaluateAsync(It.IsAny<WorkflowExpression<string>>(), It.IsAny<WorkflowExecutionContext>(), It.IsAny<TextEncoder>()))
            .ReturnsAsync((WorkflowExpression<string> expression, WorkflowExecutionContext _, TextEncoder _) => expression.Expression);
        var context = new WorkflowExecutionContext(new WorkflowType { WorkflowTypeId = "t1" }, new Workflow { WorkflowId = "w1" }, new Dictionary<string, object>(), new Dictionary<string, object>(), new Dictionary<string, object>(), [], null, []);

        // Act
        var result = await kit.RunAsync(services =>
        {
            var task = ActivatorUtilities.CreateInstance<RenewAgreementTask>(services, expressions.Object, new PassThroughStringLocalizer<RenewAgreementTask>());
            task.AgreementId = agreement.ItemId;

            return task.ExecuteAsync(context, null);
        });

        // Assert
        Assert.Equal([expected], result.Outcomes);
    }

    [Fact]
    public async Task ARenewalThatIsRefused_IsTold_WithItsReasons_Once()
    {
        // Arrange
        var told = new List<string>();
        await using var kit = await AgreementChangePermissionTests.CreateKitAsync(() => false, isUser: true, configure: services =>
        {
            services.AddScoped<IAgreementTermsValidator, NoRenewals>();
            services.AddScoped<IAgreementObserver>(_ => new Told(told));
        });
        var agreement = await kit.CreateAgreementAsync(EndsInNovember);
        kit.Now = new DateTime(2026, 12, 2, 12, 0, 0, DateTimeKind.Utc);

        // Act
        await kit.RunLifecycleAsync();
        await kit.TellAsync();
        await kit.RunLifecycleAsync();
        await kit.TellAsync();

        // Assert
        Assert.Equal(AgreementStatus.Expired, (await kit.FindAgreementAsync(agreement.ItemId)).Status);
        Assert.Equal([$"{agreement.Number}: The type is no longer sold."], told);
    }

    private sealed class NoRenewals : IAgreementTermsValidator
    {
        public Task<IReadOnlyList<ValidationResult>> ValidateAsync(Agreement agreement, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ValidationResult>>(string.IsNullOrEmpty(agreement.ParentAgreementId) ? [] : [new ValidationResult("The type is no longer sold.")]);
    }

    private sealed class Told : IAgreementObserver
    {
        private readonly List<string> _told;

        public Told(List<string> told)
        {
            _told = told;
        }

        public Task OnExpiringAsync(Agreement agreement, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task OnHoursUsedAsync(Agreement agreement, int percent, AgreementBalance balance, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task OnRenewalFailedAsync(Agreement agreement, string reason, CancellationToken cancellationToken = default)
        {
            _told.Add($"{agreement.Number}: {reason}");

            return Task.CompletedTask;
        }
    }

    private static void EndsInNovember(Agreement agreement)
    {
        agreement.EndDate = new DateOnly(2026, 11, 30);
        agreement.RenewalPolicy = new AgreementRenewalPolicy { AutoRenew = true, TermMonths = 12, UpliftPercent = 10 };
        agreement.Additions = [Line()];
    }
}
