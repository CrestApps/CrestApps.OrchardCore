using System.Text.Encodings.Web;
using System.Text.Json;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.TenantHierarchy.Models;
using CrestApps.OrchardCore.TenantHierarchy.Services;
using CrestApps.OrchardCore.TenantHierarchy.Workflows;
using CrestApps.OrchardCore.Tests.TenantHierarchy.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Workflows.Activities;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tests.TenantHierarchy;

/// <summary>
/// The child tenant tasks end with Done, Busy or Failed, put the reason of a failure in the workflow output, and never put a
/// secret there. A field whose Liquid gives nothing fails the task instead of widening what it changes.
/// </summary>
public sealed class ChildTenantWorkflowTaskTests
{
    private const string Empty = "{{ nothing }}";

    [Fact]
    public async Task Create_WritesTheChildToTheOutput_WithoutAnySecret()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await using var services = harness.Build();
        var task = Create<CreateChildTenantTask>(services);
        task.DisplayName = "North";
        task.Slug = "North";
        task.Owner = "Contract:c1";
        var workflow = Workflow();

        // Act: the policy allows one recipe, so the task does not have to name it.
        var result = await task.ExecuteAsync(workflow, Activity(task));

        // Assert
        var output = Output(workflow, "ChildTenant");
        var json = JsonSerializer.Serialize(output);

        Assert.Equal(["Done"], result.Outcomes);
        Assert.Null(output["Error"]);
        Assert.True((bool)output["Created"]);
        Assert.Equal("north", output["Slug"]);
        Assert.Equal("https://north.firm.platform.com", output["Address"]);
        Assert.Equal("Contract:c1", output["Owner"]);
        Assert.Equal("Ready", output["Status"]);
        Assert.DoesNotContain("hunter2", json, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-canary", json, StringComparison.Ordinal);
        Assert.DoesNotContain("password", json, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Workflow: Onboarding", Assert.Single(await harness.EntryStore.ListAsync()).CreatedByName);
    }

    [Fact]
    public async Task Create_RetriedInTheSameWorkflow_DoesNotCreateASecondChild()
    {
        // Arrange: no owner, so only the workflow and the activity recognize the request.
        await using var harness = await ParentToolHarness.CreateAsync();
        await using var services = harness.Build();
        var task = Create<CreateChildTenantTask>(services);
        task.DisplayName = "North";
        task.Slug = "north";

        // Act
        var first = await task.ExecuteAsync(Workflow(), Activity(task));
        var retried = await task.ExecuteAsync(Workflow(), Activity(task));
        var otherRun = await task.ExecuteAsync(Workflow("w2"), Activity(task));

        // Assert
        Assert.Equal(["Done"], first.Outcomes);
        Assert.Equal(["Done"], retried.Outcomes);
        Assert.Equal(["Failed"], otherRun.Outcomes);
        Assert.Single(await harness.EntryStore.ListAsync());
    }

    [Fact]
    public async Task Create_WhoseSetupFails_EndsWithFailedAndTheReason()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        harness.SetupError = "The recipe failed.";
        await using var services = harness.Build();
        var task = Create<CreateChildTenantTask>(services);
        task.DisplayName = "North";
        task.Slug = "north";
        task.OutputName = "Site";
        var workflow = Workflow();

        // Act
        var result = await task.ExecuteAsync(workflow, Activity(task));

        // Assert
        var output = Output(workflow, "Site");

        Assert.Equal(["Failed"], result.Outcomes);
        Assert.Equal("The recipe failed.", output["Error"]);
        Assert.Equal("Failed", output["Status"]);
    }

    [Fact]
    public async Task AnUnexpectedError_EndsWithFailed_AndIsNotRepeatedInTheOutput()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("north");
        await using var services = harness.Build();
        var evaluator = new Mock<IWorkflowExpressionEvaluator>();
        evaluator
            .Setup(service => service.EvaluateAsync(It.IsAny<WorkflowExpression<string>>(), It.IsAny<WorkflowExecutionContext>(), It.IsAny<TextEncoder>()))
            .ThrowsAsync(new InvalidOperationException("Server=db;Password=hunter2"));
        var task = ActivatorUtilities.CreateInstance<SuspendChildTenantTask>(services, evaluator.Object);
        task.TenantName = "north";
        var workflow = Workflow();

        // Act
        var result = await task.ExecuteAsync(workflow, Activity(task));

        // Assert
        Assert.Equal(["Failed"], result.Outcomes);
        Assert.DoesNotContain("hunter2", (string)Output(workflow, "ChildTenant")["Error"], StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Empty, "Contract:c1")]
    [InlineData("north", Empty)]
    [InlineData("north", "not a record")]
    [InlineData(null, null)]
    public async Task Suspend_WithAFieldThatGivesNothing_ChangesNothing(string tenantName, string owner)
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        var entry = await harness.AddChildAsync("north");
        entry.Owner = new RecordRef("Contract", "c1");
        await harness.EntryStore.SaveAsync(entry);
        await harness.EntryStore.SaveChangesAsync();
        await using var services = harness.Build();
        var task = Create<SuspendChildTenantTask>(services);
        task.TenantName = tenantName;
        task.Owner = owner;
        task.AllOfOwner = true;
        var workflow = Workflow();

        // Act
        var result = await task.ExecuteAsync(workflow, Activity(task));

        // Assert
        Assert.Equal(["Failed"], result.Outcomes);
        Assert.False(string.IsNullOrEmpty((string)Output(workflow, "ChildTenant")["Error"]));
        Assert.Empty(harness.BrokerCalls);
    }

    [Fact]
    public async Task SuspendThenResume_ListTheChildrenAndWhetherTheyChanged()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("north");
        await using var services = harness.Build();
        var suspend = Create<SuspendChildTenantTask>(services);
        suspend.TenantName = "north";
        var resume = Create<ResumeChildTenantTask>(services);
        resume.TenantName = "north";
        var suspended = Workflow();
        var resumed = Workflow();

        // Act
        await suspend.ExecuteAsync(suspended, Activity(suspend));
        await resume.ExecuteAsync(resumed, Activity(resume));

        // Assert
        var first = Assert.IsType<Dictionary<string, object>>(Assert.Single((List<object>)Output(suspended, "ChildTenant")["ChildTenants"]));
        var second = Assert.IsType<Dictionary<string, object>>(Assert.Single((List<object>)Output(resumed, "ChildTenant")["ChildTenants"]));

        Assert.True((bool)Output(suspended, "ChildTenant")["Changed"]);
        Assert.Equal("north", first["Slug"]);
        Assert.Equal(nameof(ChildTenantRuntimeState.Suspended), first["State"]);
        Assert.Equal(nameof(ChildTenantRuntimeState.Running), second["State"]);
    }

    [Fact]
    public async Task Resume_OfAChildAPersonSuspended_FailsWithTheReason_UnlessTheOptionIsOn()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("north");
        await using var services = harness.Build();
        await services.GetRequiredService<ChildTenantManager>().SuspendAsync("entry-north", "Abuse report");
        var resume = Create<ResumeChildTenantTask>(services);
        resume.TenantName = "north";
        var kept = Workflow();
        var asked = Workflow();

        // Act
        var keptResult = await resume.ExecuteAsync(kept, Activity(resume));
        resume.IncludeSuspendedByPerson = true;
        var askedResult = await resume.ExecuteAsync(asked, Activity(resume));

        // Assert
        var child = Assert.IsType<Dictionary<string, object>>(Assert.Single((List<object>)Output(kept, "ChildTenant")["ChildTenants"]));

        Assert.Equal(["Failed"], keptResult.Outcomes);
        Assert.True((bool)child["SuspendedByPerson"]);
        Assert.Equal("Abuse report", child["SuspensionReason"]);
        Assert.Equal(["Done"], askedResult.Outcomes);
    }

    [Fact]
    public async Task Suspend_KeepsItsReason_AndListsWhatItSkipped()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("north");
        await harness.AddChildAsync("south", ChildTenantStatus.Failed, ChildTenantRuntimeState.Uninitialized);

        foreach (var entry in await harness.EntryStore.ListAsync())
        {
            entry.Owner = new RecordRef("Contract", "c1");
            await harness.EntryStore.SaveAsync(entry);
        }

        await harness.EntryStore.SaveChangesAsync();
        await using var services = harness.Build();
        var suspend = Create<SuspendChildTenantTask>(services);
        suspend.Owner = "Contract:c1";
        suspend.Reason = "Invoice 12 is overdue";
        var workflow = Workflow();

        // Act
        var result = await suspend.ExecuteAsync(workflow, Activity(suspend));

        // Assert
        var output = Output(workflow, "ChildTenant");
        var child = Assert.IsType<Dictionary<string, object>>(Assert.Single((List<object>)output["ChildTenants"]));
        var skipped = Assert.IsType<Dictionary<string, object>>(Assert.Single((List<object>)output["Skipped"]));
        var suspension = (await harness.EntryStore.FindByEntryIdAsync("entry-north")).Suspension;

        Assert.Equal(["Done"], result.Outcomes);
        Assert.Equal("Invoice 12 is overdue", child["SuspensionReason"]);
        Assert.Equal("Workflow: Onboarding", child["SuspendedBy"]);
        Assert.False((bool)child["SuspendedByPerson"]);
        Assert.Equal("south", skipped["Slug"]);
        Assert.False(string.IsNullOrEmpty((string)skipped["Error"]));
        Assert.True(suspension.CanBeLiftedByAutomation);
        Assert.Equal("Invoice 12 is overdue", suspension.Reason);
    }

    [Fact]
    public async Task ATaskThatFindsTheChildLocked_EndsWithBusy()
    {
        // Arrange
        await using var harness = await ParentToolHarness.CreateAsync();
        await harness.AddChildAsync("north");
        harness.HeldLocks.Add("TenantHierarchy:Child:entry-north");
        harness.HeldLocks.Add($"TenantHierarchy:Create:{harness.Settings.TenantId}");
        await using var services = harness.Build();
        var suspend = Create<SuspendChildTenantTask>(services);
        suspend.TenantName = "north";
        var create = Create<CreateChildTenantTask>(services);
        create.DisplayName = "South";
        create.Slug = "south";
        var workflow = Workflow();

        // Act
        var suspended = await suspend.ExecuteAsync(workflow, Activity(suspend));
        var output = Output(workflow, "ChildTenant");
        var created = await create.ExecuteAsync(Workflow(), Activity(create));

        // Assert
        Assert.Equal(["Busy"], suspended.Outcomes);
        Assert.True((bool)output["Busy"]);
        Assert.False(string.IsNullOrEmpty((string)output["Error"]));
        Assert.Equal(["Busy"], created.Outcomes);
    }

    private static T Create<T>(IServiceProvider services)
        where T : class, IActivity
    {
        var evaluator = new Mock<IWorkflowExpressionEvaluator>();

        // Every field gives its own text, except the one that stands for Liquid without a value.
        evaluator
            .Setup(service => service.EvaluateAsync(It.IsAny<WorkflowExpression<string>>(), It.IsAny<WorkflowExecutionContext>(), It.IsAny<TextEncoder>()))
            .Returns((WorkflowExpression<string> expression, WorkflowExecutionContext _, TextEncoder _) => Task.FromResult(expression.Expression == Empty ? string.Empty : expression.Expression));

        return ActivatorUtilities.CreateInstance<T>(services, evaluator.Object);
    }

    private static ActivityContext Activity(IActivity activity)
        => new() { Activity = activity, ActivityRecord = new ActivityRecord { ActivityId = "a1", Name = activity.Name } };

    private static Dictionary<string, object> Output(WorkflowExecutionContext workflow, string name)
        => Assert.IsType<Dictionary<string, object>>(workflow.Output[name]);

    private static WorkflowExecutionContext Workflow(string workflowId = "w1")
        => new(
            new WorkflowType { WorkflowTypeId = "t1", Name = "Onboarding" },
            new Workflow { WorkflowId = workflowId },
            new Dictionary<string, object>(),
            new Dictionary<string, object>(),
            new Dictionary<string, object>(),
            [],
            null,
            []);
}
