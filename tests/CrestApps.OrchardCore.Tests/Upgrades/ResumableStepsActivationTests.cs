using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Tests.Upgrades;

/// <summary>
/// Issue #1802: a migration's deferred task was part of the tenant's activation, so its work was done before the site
/// answered. A step a migration asks for keeps that: its first batch runs in the activation, and only what is left waits
/// for the background task. The shell scopes are Orchard Core's own, opened as the activation opens them.
/// </summary>
public sealed class ResumableStepsActivationTests
{
    private readonly ResumableStepsDocument _document = new();
    private readonly RecordingLogger<ResumableSteps> _log = new();

    [Fact]
    public async Task TheFirstBatch_RunsAsTheActivationEnds_AfterTheMigrations()
    {
        // Arrange
        var step = new TestStep(batches: 1);
        var ranInTheMigration = -1;

        // Act
        await ActivateAsync(step, async steps =>
        {
            await steps.RequestAtActivationAsync(TestStep.StepName, new Dictionary<string, string> { ["Key"] = "Value" });
            ranInTheMigration = step.Runs;
        });

        // Assert
        Assert.Equal(0, ranInTheMigration);
        Assert.Equal(1, step.Runs);
        Assert.Equal("Value", step.Data);
        Assert.Empty(_document.Pending);
    }

    [Fact]
    public async Task WhatIsLeft_StaysPending_ForTheBackgroundTask()
    {
        // Arrange
        var step = new TestStep(batches: 3);

        // Act
        await ActivateAsync(step, steps => steps.RequestAtActivationAsync(TestStep.StepName));

        // Assert
        Assert.Equal(1, step.Runs);
        Assert.Equal("1", _document.Pending[TestStep.StepName].Cursor);
    }

    /// <summary>
    /// A failure must neither stop the tenant from starting nor lose the work.
    /// </summary>
    [Fact]
    public async Task AFailingFirstBatch_IsLogged_AndTheStepStaysPending()
    {
        // Arrange
        var step = new TestStep(batches: 1) { Failure = new InvalidOperationException("The database went away.") };

        // Act
        await ActivateAsync(step, steps => steps.RequestAtActivationAsync(TestStep.StepName));

        // Assert
        Assert.Contains(TestStep.StepName, _document.Pending.Keys);
        Assert.Single(_log.At(LogLevel.Error));
    }

    // Runs the migrations of a tenant that isn't activated yet, in the scope Orchard Core activates it in.
    private async Task ActivateAsync(TestStep step, Func<ResumableSteps, Task> migrate)
    {
        var shellHost = new Mock<IShellHost>();
        var services = new ServiceCollection()
            .AddSingleton(shellHost.Object)
            .AddSingleton<ILogger<ResumableSteps>>(_log)
            .AddSingleton<ILogger<ShellScope>>(new RecordingLogger<ShellScope>())
            .AddSingleton<IResumableStep>(step)
            .AddSingleton(CheckoutMigrationTestHelper.Steps(_document))
            .BuildServiceProvider();
        var context = new ShellContext { Settings = new ShellSettings { Name = "Default" }, ServiceProvider = services };

        shellHost.Setup(host => host.GetScopeAsync(It.IsAny<ShellSettings>())).ReturnsAsync(() => new ShellScope(context));

        await new ShellScope(context).UsingAsync(scope => migrate(scope.ServiceProvider.GetRequiredService<ResumableSteps>()), activateShell: false);
    }

    private sealed class TestStep : IResumableStep
    {
        public const string StepName = "Test.Step";

        private readonly int _batches;

        public TestStep(int batches)
        {
            _batches = batches;
        }

        public string Name => StepName;

        public int Runs { get; private set; }

        public string Data { get; private set; }

        public Exception Failure { get; init; }

        public Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
        {
            Runs++;
            Data = context.Data.TryGetValue("Key", out var value) ? value : null;
            context.Cursor = Runs.ToString(System.Globalization.CultureInfo.InvariantCulture);

            return Failure is null ? Task.FromResult(Runs == _batches) : throw Failure;
        }
    }
}
