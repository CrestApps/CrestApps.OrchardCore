using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Commerce.Services;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Commerce;

/// <summary>
/// Commerce › Set up your store lists, runs and skips its steps through <see cref="StoreSetupGuide"/>. These tests pin
/// what the page did before the code moved there: the steps' order, which is done or skipped, the step to do now, and
/// that a quick action that ran, or a skip, is recorded in the site settings while a failed one records nothing.
/// </summary>
public sealed class StoreSetupGuideTests
{
    private readonly StoreSetupSettings _progress = new();
    private readonly Mock<ISite> _site = new();
    private readonly Mock<ISiteService> _siteService = new();

    public StoreSetupGuideTests()
    {
        _site.Setup(value => value.Properties).Returns(new JsonObject());
        _site.Setup(value => value.GetOrCreate<StoreSetupSettings>()).Returns(_progress);
        _siteService.Setup(value => value.LoadSiteSettingsAsync()).ReturnsAsync(_site.Object);
    }

    /// <summary>
    /// The steps come by order, then by name; a step that knows its state says it, and the others are done when
    /// recorded so; a step is skipped only when not done.
    /// </summary>
    [Fact]
    public async Task DescribeAsync_OrdersTheSteps_AndTellsWhichAreDoneOrSkipped()
    {
        // Arrange
        _progress.Completed.AddRange(["tax", "shipping"]);
        _progress.Skipped.AddRange(["payments", "shipping"]);
        IStoreSetupStep[] steps =
        [
            new FakeStep("shipping", 20, isDone: null),
            new FakeStep("tax", 10, isDone: false),
            new FakeStep("payments", 20, isDone: null),
            new FakeStep("currency", 10, isDone: true),
        ];

        // Act
        var model = await StoreSetupGuide.DescribeAsync(steps, _progress, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(["currency", "tax", "payments", "shipping"], model.Steps.Select(step => step.Name));
        Assert.Equal([true, false, false, true], model.Steps.Select(step => step.IsDone));
        Assert.Equal([false, false, true, false], model.Steps.Select(step => step.IsSkipped));
        Assert.Equal("tax", model.Current);
    }

    /// <summary>
    /// A step that the site has nothing for is left out.
    /// </summary>
    [Fact]
    public async Task DescribeAsync_LeavesOutAStepThatHasNothingToSay()
    {
        // Arrange
        var silent = new Mock<IStoreSetupStep>();
        silent.Setup(step => step.DescribeAsync(It.IsAny<CancellationToken>())).ReturnsAsync((StoreSetupStepDescription)null);

        // Act
        var model = await StoreSetupGuide.DescribeAsync([silent.Object, new FakeStep("tax", 10, isDone: false)], _progress, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("tax", Assert.Single(model.Steps).Name);
    }

    /// <summary>
    /// The step to do now is the first required one left; when only optional ones are left, the first of those.
    /// </summary>
    [Fact]
    public async Task DescribeAsync_PicksARequiredStepBeforeAnOptionalOne()
    {
        // Arrange
        IStoreSetupStep[] steps =
        [
            new FakeStep("marketing", 1, isDone: null, isOptional: true),
            new FakeStep("tax", 2, isDone: null),
            new FakeStep("reviews", 3, isDone: null, isOptional: true),
        ];

        // Act
        var withRequired = await StoreSetupGuide.DescribeAsync(steps, _progress, TestContext.Current.CancellationToken);

        _progress.Completed.Add("tax");
        var optionalOnly = await StoreSetupGuide.DescribeAsync(steps, _progress, TestContext.Current.CancellationToken);

        _progress.Skipped.AddRange(["marketing", "reviews"]);
        var nothingLeft = await StoreSetupGuide.DescribeAsync(steps, _progress, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("tax", withRequired.Current);
        Assert.Equal("marketing", optionalOnly.Current);
        Assert.Null(nothingLeft.Current);
    }

    /// <summary>
    /// A quick action that ran records its step as done, once, and no longer skipped, and saves the site settings.
    /// </summary>
    [Fact]
    public async Task RunAsync_WhenTheActionSucceeds_RecordsTheStepDone()
    {
        // Arrange
        _progress.Completed.Add("currency");
        _progress.Skipped.Add("currency");
        var step = new FakeStep("currency", 1, isDone: null) { Result = StoreSetupActionResult.Success(new LocalizedString("Done", "Done")) };
        var values = new Dictionary<string, string> { ["currency"] = "EUR" };

        // Act
        var result = await StoreSetupGuide.RunAsync(step, new StoreSetupActionContext { Values = values }, _siteService.Object, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal("EUR", Assert.Single(step.Runs).Values["currency"]);
        Assert.Equal(["currency"], _progress.Completed);
        Assert.Empty(_progress.Skipped);
        _siteService.Verify(value => value.UpdateSiteSettingsAsync(_site.Object), Times.Once);
    }

    /// <summary>
    /// A quick action that failed, or a step without one, records nothing.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunAsync_WhenTheActionFailsOrThereIsNone_RecordsNothing(bool hasAction)
    {
        // Arrange
        _progress.Skipped.Add("currency");
        var step = new FakeStep("currency", 1, isDone: null)
        {
            Result = hasAction ? StoreSetupActionResult.Failure(new LocalizedString("Failed", "That did not work.")) : null,
        };

        // Act
        var result = await StoreSetupGuide.RunAsync(step, new StoreSetupActionContext(), _siteService.Object, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(hasAction, result is not null);
        Assert.Empty(_progress.Completed);
        Assert.Equal(["currency"], _progress.Skipped);
        _siteService.Verify(value => value.UpdateSiteSettingsAsync(It.IsAny<ISite>()), Times.Never);
    }

    /// <summary>
    /// Skipping a step records it once; undoing the skip clears it; both save the site settings.
    /// </summary>
    [Fact]
    public async Task SkipAsync_RecordsTheSkipOnce_AndUndoClearsIt()
    {
        // Arrange
        var step = new FakeStep("tax", 1, isDone: null);

        // Act
        await StoreSetupGuide.SkipAsync(step, undo: false, _siteService.Object);
        await StoreSetupGuide.SkipAsync(step, undo: false, _siteService.Object);
        var skipped = _progress.Skipped.ToArray();
        await StoreSetupGuide.SkipAsync(step, undo: true, _siteService.Object);

        // Assert
        Assert.Equal(["tax"], skipped);
        Assert.Empty(_progress.Skipped);
        _siteService.Verify(value => value.UpdateSiteSettingsAsync(_site.Object), Times.Exactly(3));
    }

    /// <summary>
    /// A step is found by its exact name.
    /// </summary>
    [Fact]
    public void Find_FindsAStepByItsExactName()
    {
        // Arrange
        IStoreSetupStep[] steps = [new FakeStep("tax", 1, isDone: null), new FakeStep("currency", 2, isDone: null)];

        // Act and Assert
        Assert.Equal("currency", StoreSetupGuide.Find(steps, "currency")?.Name);
        Assert.Null(StoreSetupGuide.Find(steps, "Currency"));
        Assert.Null(StoreSetupGuide.Find(steps, null));
    }

    private sealed class FakeStep : IStoreSetupStep
    {
        private readonly bool? _isDone;
        private readonly bool _isOptional;

        public FakeStep(string name, int order, bool? isDone, bool isOptional = false)
        {
            Name = name;
            Order = order;
            _isDone = isDone;
            _isOptional = isOptional;
        }

        public string Name { get; }

        public int Order { get; }

        public StoreSetupActionResult Result { get; init; }

        public List<StoreSetupActionContext> Runs { get; } = [];

        public Task<StoreSetupStepDescription> DescribeAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new StoreSetupStepDescription { Title = new LocalizedString(Name, Name), IsDone = _isDone, IsOptional = _isOptional });

        public Task<StoreSetupActionResult> RunAsync(StoreSetupActionContext context, CancellationToken cancellationToken = default)
        {
            Runs.Add(context);

            return Task.FromResult(Result);
        }
    }
}
