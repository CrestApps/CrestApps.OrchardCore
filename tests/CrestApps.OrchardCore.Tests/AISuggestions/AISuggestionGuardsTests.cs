using System.Security.Claims;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.AISuggestions.Evaluation;
using CrestApps.OrchardCore.Tests.Calendars;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.AISuggestions;

/// <summary>
/// The guardrails of every AI suggestion (WP16-T01 threat model, AI suggestions): a password or card number a customer
/// wrote never reaches the model, a decided suggestion is never decided again, and only its user (or a holder of
/// View All or Manage AI Suggestions) sees or decides it.
/// </summary>
public sealed class AISuggestionGuardsTests
{
    [Theory]
    [InlineData("My password is Hunter2! please reset", "My [secret removed] please reset")]
    [InlineData("temporary password: Xy-77_q", "[secret removed]")]
    [InlineData("PIN=4821, thanks", "[secret removed], thanks")]
    [InlineData("card 4111 1111 1111 1111 was charged", "card [secret removed] was charged")]
    [InlineData("card 4111-1111-1111-1111 was charged", "card [secret removed] was charged")]
    public void RedactSecrets_RemovesPasswordsPinsAndCardNumbers(string text, string expected)
        => Assert.Equal(expected, AISuggestionGuards.RedactSecrets(text));

    [Theory]
    [InlineData("The password is wrong again")]
    [InlineData("My password was reset yesterday")]
    [InlineData("Order 4111111111111112 is late")]
    [InlineData("Call 5551234567")]
    public void RedactSecrets_KeepsWordsAndNumbersThatAreNotSecrets(string text)
        => Assert.Equal(text, AISuggestionGuards.RedactSecrets(text));

    [Fact]
    public async Task SuggestAsync_SendsTheModelTheInputWithoutItsSecrets()
    {
        var prompts = new List<AIModelPrompt>();
        var service = AIEvaluationKit.CreateService(_ => "{\"total\": 10}", "CrestApps.OrchardCore.Expenses", prompts);

        var result = await service.SuggestAsync(new AISuggestionRequest
        {
            Kind = "test",
            Subject = new RecordRef("ticket", "ticket-1"),
            UserId = "user-1",
            TemplateId = "expenses-receipt-extraction",
            Input = "The customer wrote: my password is Hunter2! and my card is 4111 1111 1111 1111.",
        }, TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded);

        var prompt = Assert.Single(prompts);
        Assert.DoesNotContain("Hunter2!", prompt.Input, StringComparison.Ordinal);
        Assert.DoesNotContain("4111 1111 1111 1111", prompt.Input, StringComparison.Ordinal);
        Assert.Contains(AISuggestionGuards.SecretReplacement, prompt.Input, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AISuggestionStatus.Pending, AISuggestionStatus.Accepted, true)]
    [InlineData(AISuggestionStatus.Pending, AISuggestionStatus.Rejected, true)]
    [InlineData(AISuggestionStatus.AutoApplied, AISuggestionStatus.Undone, true)]
    [InlineData(AISuggestionStatus.Accepted, AISuggestionStatus.Undone, true)]
    [InlineData(AISuggestionStatus.Accepted, AISuggestionStatus.Rejected, false)]
    [InlineData(AISuggestionStatus.Rejected, AISuggestionStatus.Accepted, false)]
    [InlineData(AISuggestionStatus.Undone, AISuggestionStatus.Accepted, false)]
    [InlineData(AISuggestionStatus.Pending, AISuggestionStatus.Undone, false)]
    public void CanMove_LetsASuggestionBeDecidedOnce(AISuggestionStatus from, AISuggestionStatus to, bool expected)
        => Assert.Equal(expected, DefaultAISuggestionService.CanMove(from, to));

    [Fact]
    public async Task Access_TheSuggestionsUserSeesAndDecidesIt_OthersNeedThePermissions()
    {
        var access = new AISuggestionAccess(new ClaimAuthorization());
        var suggestion = new AISuggestion { ItemId = "s-1", UserId = "pat" };
        var owner = CalendarTestHarness.User("pat");
        var colleague = CalendarTestHarness.User("sam");
        var viewer = CalendarTestHarness.User("lee", AISuggestionsPermissions.ViewAllAISuggestions.Name);
        var manager = CalendarTestHarness.User("kim", AISuggestionsPermissions.ManageAISuggestions.Name);

        Assert.True(await access.CanViewAsync(owner, suggestion));
        Assert.True(await access.CanDecideAsync(owner, suggestion));
        Assert.False(await access.CanViewAsync(colleague, suggestion));
        Assert.False(await access.CanDecideAsync(colleague, suggestion));
        Assert.True(await access.CanViewAsync(viewer, suggestion));
        Assert.False(await access.CanDecideAsync(viewer, suggestion));
        Assert.True(await access.CanDecideAsync(manager, suggestion));
        Assert.Null(await access.GetScopeAsync(new ClaimsPrincipal(new ClaimsIdentity())));
        Assert.False(await access.CanViewAsync(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "pat")])), suggestion));
    }

    private sealed class ClaimAuthorization : IAuthorizationService
    {
        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, IEnumerable<IAuthorizationRequirement> requirements)
            => Task.FromResult(requirements.OfType<PermissionRequirement>().All(requirement => user.HasClaim(Permission.ClaimType, requirement.Permission.Name))
                ? AuthorizationResult.Success()
                : AuthorizationResult.Failed());

        public Task<AuthorizationResult> AuthorizeAsync(ClaimsPrincipal user, object resource, string policyName)
            => Task.FromResult(AuthorizationResult.Failed());
    }
}
