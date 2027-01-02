using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.AI;
using CrestApps.OrchardCore.Omnichannel.Managements.AI.Access;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.AITools;

/// <summary>
/// Who may call the CRM tools whose answer depends on the call: whose activities are listed or completed, what is deleted,
/// and the contact whose opt-out is read or recorded.
/// </summary>
public sealed class OmnichannelToolAccessTests
{
    private readonly OmnichannelToolHarness _harness = new();

    [Theory]
    [InlineData(null, "ListActivities")]
    [InlineData("mine", "ListActivities")]
    [InlineData("contact", "ListContactActivities")]
    [InlineData("All", "ManageActivities")]
    public async Task ListingActivities_NeedsThePermissionOfTheScope(string scope, string permission)
    {
        // Arrange
        _harness.AddContact();
        var arguments = new Dictionary<string, object> { ["scope"] = scope, ["contactContentItemId"] = "contact-1" };

        // Act
        var held = await DecideAsync(ListOmnichannelActivitiesTool.TheName, arguments, permission);
        var missing = await DecideWithoutAsync(permission, ListOmnichannelActivitiesTool.TheName, arguments);

        // Assert
        Assert.True(held.IsAllowed);
        Assert.False(missing.IsAllowed);
    }

    [Theory]
    [InlineData("contact", "missing")]
    [InlineData("contact", null)]
    [InlineData("everything", "contact-1")]
    public async Task ListingActivities_OfNoContact_OrAnUnknownScope_IsRefused(string scope, string contactId)
    {
        // Arrange
        _harness.AddContact();

        // Act & Assert
        Assert.False((await DecideAsync(ListOmnichannelActivitiesTool.TheName, new() { ["scope"] = scope, ["contactContentItemId"] = contactId })).IsAllowed);
    }

    [Fact]
    public async Task AnActivity_IsRead_ByItsAgent_ByWhoMaySeeItsContact_AndByWhoManagesActivities()
    {
        // Arrange
        _harness.AddContact();
        _harness.AddActivity("own", activity =>
        {
            activity.AssignedToId = AgentToolTestContext.UserId;
            activity.ContactContentItemId = null;
        });
        _harness.AddActivity("contact");
        _harness.AddActivity("nobody", activity => activity.ContactContentItemId = null);

        // Act & Assert
        Assert.True((await ReadAsync("own", "ListActivities")).IsAllowed);
        Assert.False((await ReadAsync("contact", "ListActivities")).IsAllowed);
        Assert.True((await ReadAsync("contact", "ListActivities", "ListContactActivities")).IsAllowed);
        Assert.False((await ReadAsync("nobody", "ListActivities", "ListContactActivities")).IsAllowed);
        Assert.True((await ReadAsync("nobody", "ManageActivities")).IsAllowed);
        Assert.False((await ReadAsync("own", "ListContactActivities")).IsAllowed);

        Task<AIToolAccessDecision> ReadAsync(string id, params string[] held)
            => DecideAsync(GetOmnichannelActivityTool.TheName, new() { ["id"] = id }, held);
    }

    [Fact]
    public async Task CompletingAnActivity_IsCheckedOnTheActivity()
    {
        // Arrange: the permission is granted on the agent's own activity, as the authorization handler does.
        var own = _harness.AddActivity("own");
        _harness.AddActivity("other");
        var services = _harness.Build(authorize: (permission, resource) => permission.Name == "CompleteActivity" && ReferenceEquals(resource, own));

        // Act
        var allowed = await AIToolAccessTestServices.DecideAsync(CompleteOmnichannelActivityTool.TheName, services, new() { ["id"] = "own" });
        var other = await AIToolAccessTestServices.DecideAsync(CompleteOmnichannelActivityTool.TheName, services, new() { ["id"] = "other" });
        var missing = await AIToolAccessTestServices.DecideAsync(CompleteOmnichannelActivityTool.TheName, services, new() { ["id"] = "gone" });

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.False(other.IsAllowed);
        Assert.Equal(other.Reason.Replace("'other'", "'gone'", StringComparison.Ordinal), missing.Reason);
    }

    [Theory]
    [InlineData("CompleteOwnActivity", true, false, false)]
    [InlineData("ListActivities", true, false, true)]
    [InlineData("EditActivity", false, false, true)]
    [InlineData("ManageSubjectFlows", false, true, false)]
    [InlineData("ManageActivityBatches", false, true, false)]
    [InlineData("SomethingElse", false, false, false)]
    public async Task AUserWhoHoldsOneOfThePermissions_MayPickTheTool(string held, bool activities, bool deleting, bool consent)
    {
        // Arrange
        var services = _harness.Build(authorize: (permission, _) => permission.Name == held);
        var user = new ClaimsPrincipal(new ClaimsIdentity("test"));

        // Act & Assert
        Assert.Equal(activities, await ActivatorUtilities.CreateInstance<OmnichannelActivityPolicy>(services).CanOfferAsync(user));
        Assert.Equal(deleting, await ActivatorUtilities.CreateInstance<DeleteOmnichannelRecordPolicy>(services).CanOfferAsync(user));
        Assert.Equal(consent, await ActivatorUtilities.CreateInstance<ContactConsentPolicy>(services).CanOfferAsync(user));
    }

    [Theory]
    [InlineData("cadence", "ManageCadences")]
    [InlineData("SubjectAction", "ManageSubjectFlows")]
    public async Task DeletingARecord_NeedsThePermissionOfItsKind(string kind, string permission)
    {
        // Arrange
        var arguments = new Dictionary<string, object> { ["kind"] = kind, ["id"] = "record-1" };

        // Act & Assert
        Assert.True((await DecideAsync(DeleteOmnichannelRecordTool.TheName, arguments, permission)).IsAllowed);
        Assert.False((await DecideWithoutAsync(permission, DeleteOmnichannelRecordTool.TheName, arguments)).IsAllowed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("campaign")]
    public async Task DeletingARecord_OfAnUnknownKind_IsRefused(string kind)
    {
        // Act & Assert
        Assert.False((await DecideAsync(DeleteOmnichannelRecordTool.TheName, new() { ["kind"] = kind, ["id"] = "record-1" })).IsAllowed);
    }

    [Theory]
    [InlineData(OmnichannelActivityBatchStatus.New, false, true)]
    [InlineData(OmnichannelActivityBatchStatus.Loading, false, true)]
    [InlineData(OmnichannelActivityBatchStatus.Loaded, false, false)]
    [InlineData(OmnichannelActivityBatchStatus.Loaded, true, true)]
    public async Task DeletingALoadedActivityLoad_NeedsItsOwnPermission(OmnichannelActivityBatchStatus status, bool mayDeleteLoaded, bool expected)
    {
        // Arrange
        _harness.Batches.Add(new OmnichannelActivityBatch { ItemId = "batch-1", Status = status });
        string[] held = mayDeleteLoaded ? ["ManageActivityBatches", "DeleteLoadedActivityBatches"] : ["ManageActivityBatches"];

        // Act & Assert
        Assert.Equal(expected, (await DecideAsync(DeleteActivityBatchTool.TheName, new() { ["id"] = "batch-1" }, held)).IsAllowed);
        Assert.False((await DecideAsync(DeleteActivityBatchTool.TheName, new() { ["id"] = "batch-1" }, "DeleteLoadedActivityBatches")).IsAllowed);
        Assert.False((await DecideAsync(DeleteActivityBatchTool.TheName, new() { ["id"] = "gone" }, held)).IsAllowed);
    }

    [Theory]
    [InlineData(RecordContactOptOutTool.TheName, "EditActivity", "EditContent")]
    [InlineData(CheckContactConsentTool.TheName, "EditActivity", "ViewContent")]
    [InlineData(CheckContactConsentTool.TheName, "ListActivities", "ViewContent")]
    public async Task TheOptOutOfAContact_NeedsToWorkActivities_AndTheRightToTheContact(string toolName, string activityPermission, string contactPermission)
    {
        // Arrange
        _harness.AddContact().Weld<OmnichannelContactPart>();
        _harness.AddContact("not-a-contact");
        var contact = new Dictionary<string, object> { ["contactId"] = "contact-1" };

        // Act
        var allowed = await DecideAsync(toolName, contact, activityPermission, contactPermission);
        var withoutContact = await DecideAsync(toolName, contact, activityPermission);
        var withoutActivities = await DecideAsync(toolName, contact, contactPermission);
        var missing = await DecideAsync(toolName, new() { ["contactId"] = "not-a-contact" }, activityPermission, contactPermission);
        var addressOnly = await DecideAsync(toolName, new() { ["address"] = "+15551234567" }, activityPermission);
        var addressWithoutActivities = await DecideAsync(toolName, new() { ["address"] = "+15551234567" }, contactPermission);

        // Assert
        Assert.True(allowed.IsAllowed);
        Assert.False(withoutContact.IsAllowed);
        Assert.False(withoutActivities.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.Equal(withoutContact.Reason.Replace("contact-1", "not-a-contact", StringComparison.Ordinal), missing.Reason);
        Assert.True(addressOnly.IsAllowed);
        Assert.False(addressWithoutActivities.IsAllowed);
    }

    [Fact]
    public async Task RecordingAnOptOut_NeedsToEditActivities()
    {
        // Act & Assert
        Assert.False((await DecideAsync(RecordContactOptOutTool.TheName, new() { ["address"] = "+15551234567" }, "ListActivities")).IsAllowed);
    }

    [Fact]
    public async Task AFollowUp_IsCreatedForAContactTheCallerMayView()
    {
        // Arrange
        _harness.AddContact().Weld(new OmnichannelContactPart());
        _harness.AddContact("account-1");
        var services = _harness.Build(authorize: (permission, _) => permission.Name is "EditActivity" or "ViewContent");

        // Act & Assert
        Assert.True((await CreateAsync(services, "contact-1")).IsAllowed);
        Assert.False((await CreateAsync(services, "account-1")).IsAllowed);
        Assert.False((await CreateAsync(services, null)).IsAllowed);
        Assert.False((await CreateAsync(_harness.Build(authorize: (permission, _) => permission.Name == "EditActivity"), "contact-1")).IsAllowed);
        Assert.False((await CreateAsync(_harness.Build(authorize: (permission, _) => permission.Name == "ViewContent"), "contact-1")).IsAllowed);

        static Task<AIToolAccessDecision> CreateAsync(IServiceProvider services, string contactId)
            => AIToolAccessTestServices.DecideAsync(CreateOmnichannelActivityTool.TheName, services, new() { ["contactId"] = contactId });
    }

    [Fact]
    public async Task ChangingActivities_IsCheckedOnEachOfThem()
    {
        // Arrange: the permission is granted on the agent's own activity, as the authorization handler does.
        var own = _harness.AddActivity("own");
        _harness.AddActivity("other");
        var services = _harness.Build(authorize: (permission, resource) => permission.Name == "EditActivity" && ReferenceEquals(resource, own));

        // Act & Assert
        Assert.True((await UpdateAsync("own")).IsAllowed);
        Assert.False((await UpdateAsync("own", "other")).IsAllowed);
        Assert.False((await UpdateAsync("gone")).IsAllowed);
        Assert.False((await UpdateAsync()).IsAllowed);

        Task<AIToolAccessDecision> UpdateAsync(params string[] ids)
            => AIToolAccessTestServices.DecideAsync(UpdateOmnichannelActivitiesTool.TheName, services, new() { ["ids"] = ids });
    }

    private Task<AIToolAccessDecision> DecideAsync(string toolName, Dictionary<string, object> arguments, params string[] held)
    {
        var services = _harness.Build(authorize: (permission, _) => held.Length == 0 || held.Contains(permission.Name));

        return AIToolAccessTestServices.DecideAsync(toolName, services, arguments);
    }

    private Task<AIToolAccessDecision> DecideWithoutAsync(string missing, string toolName, Dictionary<string, object> arguments)
    {
        var services = _harness.Build(authorize: (permission, _) => permission.Name != missing);

        return AIToolAccessTestServices.DecideAsync(toolName, services, arguments);
    }
}
