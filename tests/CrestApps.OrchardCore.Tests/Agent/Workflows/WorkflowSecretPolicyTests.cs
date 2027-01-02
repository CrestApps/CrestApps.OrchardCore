using System.Security.Claims;
using System.Text.Json.Nodes;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Agent.Workflows;
using CrestApps.OrchardCore.AI.Agent.Workflows.Access;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Agent.Workflows;

/// <summary>
/// 'Send Signed Webhook' signs what the workflow writes with a secret and sends it to an address of the workflow's choice, so
/// a tool that writes a workflow asks for the permission to view secrets when it names one, as the designer does.
/// </summary>
public sealed class WorkflowSecretPolicyTests
{
    [Theory]
    [InlineData("""{"Url":"https://example.com","SecretName":"Stripe.WebhookSecret"}""", false, false)]
    [InlineData("""{"Url":"https://example.com","SecretName":"Stripe.WebhookSecret"}""", true, true)]
    [InlineData("""{"Url":"https://example.com","secretname":"Stripe.WebhookSecret"}""", false, false)]
    [InlineData("""{"Url":"https://example.com","SecretName":" "}""", false, true)]
    [InlineData("""{"Url":"https://example.com"}""", false, true)]
    public async Task EditWorkflowDraft_NamingASecret_TakesViewSecrets(string properties, bool canViewSecrets, bool expected)
    {
        // Arrange
        var operations = $$"""[ { "op": "addActivity", "alias": "send", "activity": "SendSignedWebhookTask", "properties": {{properties}} } ]""";
        var policy = new EditWorkflowDraftPolicy(CreateAuthorization(canViewSecrets));

        // Act: a model sends the list as JSON or as JSON text.
        var asJson = await policy.AuthorizeAsync(CreateContext<EditWorkflowDraftTool, EditWorkflowDraftPolicy>(EditWorkflowDraftTool.TheName, "operations", JsonNode.Parse(operations)), TestContext.Current.CancellationToken);
        var asText = await policy.AuthorizeAsync(CreateContext<EditWorkflowDraftTool, EditWorkflowDraftPolicy>(EditWorkflowDraftTool.TheName, "operations", operations), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected, asJson.IsAllowed);
        Assert.Equal(expected, asText.IsAllowed);

        if (!expected)
        {
            Assert.Contains("View secrets", asJson.Reason, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CreateOrUpdateWorkflow_NamingASecret_TakesViewSecrets(bool canViewSecrets)
    {
        // Arrange: a recipe may hold comments, which the tool skips.
        const string recipe = """
            { "steps": [ { "name": "WorkflowType", /* signs */ "data": [ { "Activities": [
              { "Name": "SendSignedWebhookTask", "Properties": { "Url": "https://example.com", "SecretName": "Stripe.WebhookSecret", } } ] } ] } ] }
            """;
        var policy = new ImportWorkflowPolicy(CreateAuthorization(canViewSecrets));

        // Act
        var decision = await policy.AuthorizeAsync(CreateContext<CreateOrUpdateWorkflowTool, ImportWorkflowPolicy>(CreateOrUpdateWorkflowTool.TheName, "recipe", recipe), TestContext.Current.CancellationToken);
        var asJson = await policy.AuthorizeAsync(
            CreateContext<CreateOrUpdateWorkflowTool, ImportWorkflowPolicy>(
                CreateOrUpdateWorkflowTool.TheName,
                "recipe",
                JsonNode.Parse("""{ "steps": [ { "name": "WorkflowType", "data": [ { "Activities": [ { "Name": "SendSignedWebhookTask", "Properties": { "SecretName": "Stripe.WebhookSecret" } } ] } ] } ] }""")),
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(canViewSecrets, decision.IsAllowed);
        Assert.Equal(canViewSecrets, asJson.IsAllowed);
    }

    [Fact]
    public async Task EditWorkflowDraft_WithoutManageWorkflows_IsRefused()
    {
        // Arrange
        var policy = new EditWorkflowDraftPolicy(new FakeAuthorizationService((_, _) => false));

        // Act
        var decision = await policy.AuthorizeAsync(CreateContext<EditWorkflowDraftTool, EditWorkflowDraftPolicy>(EditWorkflowDraftTool.TheName, "name", "New workflow"), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(decision.IsAllowed);
    }

    private static FakeAuthorizationService CreateAuthorization(bool canViewSecrets)
        => new((permission, _) => canViewSecrets || permission.Name != "ViewSecrets");

    private static AIToolAccessContext CreateContext<TTool, TPolicy>(string toolName, string argument, object value)
        where TTool : AIFunction
        where TPolicy : AIToolPermissionPolicy
        => new(
            AIToolAccessTestServices.Register<TTool>(toolName, builder => builder.RequirePolicy<TPolicy>()),
            new ClaimsPrincipal(new ClaimsIdentity("test")),
            new AIFunctionArguments { [argument] = value },
            new ServiceCollection().BuildServiceProvider());
}
