using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging.Abstractions;

namespace CrestApps.OrchardCore.Tests.Core.Upgrades;

/// <summary>
/// A step may be asked for again, or be told how far a request got, while the background task runs it (#1800).
/// </summary>
public sealed class ResumableStepsTests
{
    private const string Step = "Test.Step";

    /// <summary>
    /// The background task saved each value as it was when its pass began.
    /// </summary>
    [Fact]
    public async Task AValueSavedDuringAPass_IsKept_WhenTheStepLeftIt()
    {
        // Arrange
        var document = new ResumableStepsDocument();
        var steps = CheckoutMigrationTestHelper.Steps(document);
        await steps.RequestAsync(Step, new Dictionary<string, string> { ["left"] = "1", ["changed"] = "1", ["removed"] = "1" });
        var step = new CallbackStep(async context =>
        {
            context.Data["changed"] = "by the step";
            context.Data.Remove("removed");
            await steps.RequestAsync(Step, new Dictionary<string, string> { ["left"] = "2", ["changed"] = "2", ["new"] = "2" });
        });

        // Act
        await steps.RunPendingAsync([step], NullLogger.Instance, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(
            [("changed", "by the step"), ("left", "2"), ("new", "2")],
            document.Pending[Step].Data.OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => (entry.Key, entry.Value)));
    }

    private sealed class CallbackStep : IResumableStep
    {
        private readonly Func<ResumableStepContext, Task> _run;

        public CallbackStep(Func<ResumableStepContext, Task> run)
        {
            _run = run;
        }

        public string Name => Step;

        public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
        {
            await _run(context);

            return false;
        }
    }
}
