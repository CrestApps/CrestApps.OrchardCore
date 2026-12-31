using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Documents;

namespace CrestApps.OrchardCore.Tests.Core.YesSql.Upgrades;

public sealed class ResumableStepsTests
{
    private const string StepName = "Tests.Step";

    [Fact]
    public async Task RunPendingAsync_RunThatChangedNothing_KeepsWhatAnotherProcessSavedMeanwhile()
    {
        // Act: such as a run that found the other process at the same work.
        var kept = await RunWhileAnotherProcessSavesAsync(_ => { });

        // Assert
        Assert.Equal("cursor of the other process", kept.Cursor);
        Assert.Equal("data of the other process", kept.Data["key"]);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task RunPendingAsync_RunThatChangedSomething_SavesItsCursorAndItsDataTogether(bool changesCursor, bool changesData)
    {
        // Act
        var kept = await RunWhileAnotherProcessSavesAsync(context =>
        {
            context.Cursor = changesCursor ? "changed" : context.Cursor;
            context.Data["key"] = changesData ? "changed" : context.Data["key"];
        });

        // Assert: never the cursor of one process with the data of the other.
        Assert.Equal(changesCursor ? "changed" : "cursor at the start", kept.Cursor);
        Assert.Equal(changesData ? "changed" : "data at the start", kept.Data["key"]);
    }

    private static async Task<ResumableStepContext> RunWhileAnotherProcessSavesAsync(Action<ResumableStepContext> run)
    {
        var saved = CreateDocument("of the other process");
        var documents = new Mock<IDocumentManager<ResumableStepsDocument>>();
        documents.Setup(manager => manager.GetOrCreateImmutableAsync(It.IsAny<Func<Task<ResumableStepsDocument>>>())).ReturnsAsync(CreateDocument("at the start"));
        documents.Setup(manager => manager.GetOrCreateMutableAsync(It.IsAny<Func<Task<ResumableStepsDocument>>>())).ReturnsAsync(saved);
        var step = new Mock<IResumableStep>();
        step.SetupGet(step => step.Name).Returns(StepName);
        step.Setup(step => step.RunAsync(It.IsAny<ResumableStepContext>(), It.IsAny<CancellationToken>()))
            .Callback((ResumableStepContext context, CancellationToken _) => run(context))
            .ReturnsAsync(false);

        await new ResumableSteps(documents.Object).RunPendingAsync([step.Object], NullLogger.Instance, TestContext.Current.CancellationToken);

        return saved.Pending[StepName];
    }

    private static ResumableStepsDocument CreateDocument(string suffix)
    {
        var document = new ResumableStepsDocument();
        document.Pending[StepName] = new ResumableStepContext { Cursor = $"cursor {suffix}" };
        document.Pending[StepName].Data["key"] = $"data {suffix}";

        return document;
    }
}
