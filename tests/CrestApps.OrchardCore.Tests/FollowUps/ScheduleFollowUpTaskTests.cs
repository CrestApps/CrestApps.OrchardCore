using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.FollowUps.Workflows;
using Microsoft.AspNetCore.Http;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;
using PassThroughLocalizer = CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<CrestApps.OrchardCore.FollowUps.Workflows.ScheduleFollowUpTask>;

namespace CrestApps.OrchardCore.Tests.FollowUps;

/// <summary>
/// The Schedule Follow-up task of a workflow whose schedule comes from the workflow's own data.
/// </summary>
public sealed class ScheduleFollowUpTaskTests
{
    [Theory]
    [InlineData("two days")]
    [InlineData("2147483647")]
    [InlineData("2147483647h")]
    public async Task ExecuteAsync_TakesFailed_WhenTheScheduleCannotBeRead(string schedule)
    {
        // Arrange
        var followUps = new Mock<IFollowUpService>();
        var evaluator = new Mock<IWorkflowExpressionEvaluator>();
        evaluator
            .Setup(value => value.EvaluateAsync(It.IsAny<WorkflowExpression<string>>(), It.IsAny<WorkflowExecutionContext>(), It.IsAny<System.Text.Encodings.Web.TextEncoder>()))
            .ReturnsAsync((WorkflowExpression<string> expression, WorkflowExecutionContext _, System.Text.Encodings.Web.TextEncoder _) => expression.Expression);

        var task = new ScheduleFollowUpTask(followUps.Object, new HttpContextAccessor(), Mock.Of<IClock>(), evaluator.Object, new PassThroughLocalizer())
        {
            FollowUpKind = "ProposalFollowUp",
            SubjectKind = "Proposal",
            SubjectId = "1",
            Schedule = schedule,
        };
        var workflow = new WorkflowExecutionContext(new WorkflowType(), new Workflow(), null, null, null, null, null, [], null);

        // Act
        var result = await task.ExecuteAsync(workflow, null);

        // Assert
        Assert.Equal(["Failed"], result.Outcomes);
        followUps.Verify(service => service.ScheduleAsync(It.IsAny<FollowUpRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
