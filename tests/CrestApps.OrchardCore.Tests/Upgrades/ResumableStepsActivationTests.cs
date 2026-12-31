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

    /// <summary>
    /// The first batches run one after another while requests wait for the activation, so once they took their time together
    /// the background task runs the steps that are left. The time is the activation's: the next one starts at zero.
    /// </summary>
    [Fact]
    public async Task OnceTheFirstBatchesTookTheirTime_TheStepsLeftWaitForTheBackgroundTask()
    {
        // Arrange
        var first = new TestStep(batches: 1);
        var second = new TestStep(batches: 1) { Name = "Test.Second" };
        var third = new TestStep(batches: 1) { Name = "Test.Third" };

        // Act: any batch takes longer than no time at all.
        await ActivateAsync([first, second], async steps =>
        {
            await steps.RequestAtActivationAsync(first.Name, data: null, TimeSpan.Zero);
            await steps.RequestAtActivationAsync(second.Name, new Dictionary<string, string> { ["Key"] = "Value" }, TimeSpan.Zero);
        });

        await ActivateAsync([third], steps => steps.RequestAtActivationAsync(third.Name, data: null, TimeSpan.Zero));

        // Assert
        Assert.Equal((1, 0, 1), (first.Runs, second.Runs, third.Runs));
        Assert.Equal([second.Name], _document.Pending.Keys);
        Assert.Equal("Value", _document.Pending[second.Name].Data["Key"]);
    }

    /// <summary>
    /// A step the site can't do without for a minute has its first batch run, however long the ones before it took.
    /// </summary>
    [Fact]
    public async Task AStepThatAlwaysRuns_RunsInTheActivation_OnceTheOthersTookTheirTime()
    {
        // Arrange
        var first = new TestStep(batches: 1);
        var second = new TestStep(batches: 1) { Name = "Test.Second" };
        var always = new TestStep(batches: 1) { Name = "Test.Always" };

        // Act
        await ActivateAsync([first, second, always], async steps =>
        {
            await steps.RequestAtActivationAsync(first.Name, data: null, TimeSpan.Zero);
            await steps.RequestAtActivationAsync(second.Name, data: null, TimeSpan.Zero);
            await steps.RequestAtActivationAsync(always.Name, always: true);
        });

        // Assert
        Assert.Equal((1, 0, 1), (first.Runs, second.Runs, always.Runs));
        Assert.Equal([second.Name], _document.Pending.Keys);
    }

    [Fact]
    public async Task TwoShortFirstBatches_BothRunInTheActivation()
    {
        // Arrange
        var first = new TestStep(batches: 1);
        var second = new TestStep(batches: 1) { Name = "Test.Second" };

        // Act
        await ActivateAsync([first, second], async steps =>
        {
            await steps.RequestAtActivationAsync(first.Name);
            await steps.RequestAtActivationAsync(second.Name);
        });

        // Assert
        Assert.Equal((1, 1), (first.Runs, second.Runs));
        Assert.Empty(_document.Pending);
    }

    private Task ActivateAsync(TestStep step, Func<ResumableSteps, Task> migrate)
        => ActivateAsync([step], migrate);

    // Runs the migrations of a tenant that isn't activated yet, in the scope Orchard Core activates it in.
    private async Task ActivateAsync(IReadOnlyList<TestStep> testSteps, Func<ResumableSteps, Task> migrate)
    {
        var shellHost = new Mock<IShellHost>();
        var services = new ServiceCollection()
            .AddSingleton(shellHost.Object)
            .AddSingleton<ILogger<ResumableSteps>>(_log)
            .AddSingleton<ILogger<ShellScope>>(new RecordingLogger<ShellScope>())
            .AddSingleton(CheckoutMigrationTestHelper.Steps(_document));

        foreach (var step in testSteps)
        {
            services.AddSingleton<IResumableStep>(step);
        }

        var context = new ShellContext { Settings = new ShellSettings { Name = "Default" }, ServiceProvider = services.BuildServiceProvider() };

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

        public string Name { get; init; } = StepName;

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
