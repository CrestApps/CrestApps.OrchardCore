using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Localization;
using OrchardCore.Security;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tests.AISuggestions;

/// <summary>
/// The access rule of the AI suggestion tools: a signed-in caller who may ask for suggestions, and may ask about the record the call names, with the
/// check the record's page makes.
/// </summary>
public sealed class AISuggestionToolPolicyTests
{
    [Fact]
    public async Task AuthorizeAsync_TheKindLetsTheCallerAsk_Allows()
    {
        // Arrange
        var kind = new FakeKind(allowed: "report-1");
        var policy = CreatePolicy(kind);

        // Act
        var decision = await policy.AuthorizeAsync(CreateContext(SignedIn(), new() { ["id"] = "report-1" }), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(decision.IsAllowed);
        Assert.Equal("report-1", kind.Asked.SubjectId);
        Assert.True(kind.Asked.CheckAccess);
    }

    [Fact]
    public async Task AuthorizeAsync_TheKindRefusesTheRecord_RefusesLikeForAMissingRecord()
    {
        // Arrange
        var policy = CreatePolicy(new FakeKind(allowed: "report-1"));

        // Act
        var notAllowed = await policy.AuthorizeAsync(CreateContext(SignedIn(), new() { ["id"] = "report-2" }), TestContext.Current.CancellationToken);
        var missing = await policy.AuthorizeAsync(CreateContext(SignedIn(), new() { ["id"] = "nothing" }), TestContext.Current.CancellationToken);

        // Assert: a refusal never tells which records exist.
        Assert.False(notAllowed.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.Equal(notAllowed.Reason, missing.Reason);
    }

    [Fact]
    public async Task AuthorizeAsync_NobodySignedIn_RefusesWithoutAskingTheKind()
    {
        // Arrange
        var kind = new FakeKind(allowed: "report-1");
        var policy = CreatePolicy(kind);

        // Act
        var decision = await policy.AuthorizeAsync(CreateContext(new ClaimsPrincipal(new ClaimsIdentity()), new() { ["id"] = "report-1" }), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Null(kind.Asked);
    }

    [Fact]
    public async Task AuthorizeAsync_NoRecordId_Refuses()
    {
        // Arrange
        var kind = new FakeKind(allowed: "report-1");
        var policy = CreatePolicy(kind);

        // Act
        var decision = await policy.AuthorizeAsync(CreateContext(SignedIn(), []), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Contains("id", decision.Reason, StringComparison.Ordinal);
        Assert.Null(kind.Asked);
    }

    [Fact]
    public async Task AuthorizeAsync_PassesTheOtherArgumentsToTheKind()
    {
        // Arrange: a receipt's text comes with the expense report's id.
        var kind = new FakeKind(allowed: "report-1");
        var policy = CreatePolicy(kind);

        // Act
        await policy.AuthorizeAsync(CreateContext(SignedIn(), new() { ["id"] = "report-1", ["receiptText"] = "Taxi 24.00" }), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Taxi 24.00", kind.Asked.Values["receiptText"]);
        Assert.False(kind.Asked.Values.ContainsKey("id"));
    }

    [Fact]
    public async Task AuthorizeAsync_WithoutTheRightToAskForSuggestions_RefusesWithoutAskingTheKind()
    {
        // Arrange
        var kind = new FakeKind(allowed: "report-1");
        var policy = CreatePolicy(kind, [FakeKind.Permission.Name]);

        // Act
        var decision = await policy.AuthorizeAsync(CreateContext(SignedIn(), new() { ["id"] = "report-1" }), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(decision.IsAllowed);
        Assert.Null(kind.Asked);
    }

    [Fact]
    public async Task CanOfferAsync_OffersTheToolToThoseWhoMayAskAndHoldTheKindsPermission()
    {
        // Arrange
        var granted = new List<string>();
        var policy = CreatePolicy(new FakeKind(allowed: "report-1"), granted);

        // Act
        var without = await policy.CanOfferAsync(SignedIn());
        granted.Add(FakeKind.Permission.Name);
        var withTheKindsOnly = await policy.CanOfferAsync(SignedIn());
        granted.Add(AISuggestionsPermissions.RequestAISuggestions.Name);
        var with = await policy.CanOfferAsync(SignedIn());

        // Assert
        Assert.Same(FakeKind.Permission, policy.Permission);
        Assert.False(without);
        Assert.False(withTheKindsOnly);
        Assert.True(with);
    }

    private static AISuggestionToolPolicy<FakeKind> CreatePolicy(FakeKind kind, List<string> granted = null)
    {
        // Without a list, the caller may ask for suggestions.
        granted ??= [AISuggestionsPermissions.RequestAISuggestions.Name];

        var authorization = new Mock<IAuthorizationService>();
        authorization
            .Setup(service => service.AuthorizeAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync((ClaimsPrincipal _, object _, IEnumerable<IAuthorizationRequirement> requirements) =>
                requirements.OfType<PermissionRequirement>().All(requirement => granted.Contains(requirement.Permission.Name))
                    ? AuthorizationResult.Success()
                    : AuthorizationResult.Failed());

        return new AISuggestionToolPolicy<FakeKind>(authorization.Object, kind);
    }

    private static ClaimsPrincipal SignedIn()
        => new(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u-ann")], "test"));

    private static AIToolAccessContext CreateContext(ClaimsPrincipal user, Dictionary<string, object> arguments)
    {
        return new AIToolAccessContext(
            AIToolAccessTestServices.Register<AISuggestionTool<FakeKind>>(
                AISuggestionTool<FakeKind>.ToolName(FakeKind.KindName),
                builder => builder.AsWrite().RequirePolicy<AISuggestionToolPolicy<FakeKind>>()),
            user,
            new AIFunctionArguments(arguments),
            new ServiceCollection().BuildServiceProvider());
    }

    public sealed class FakeKind : AISuggestionKindBase
    {
        public const string KindName = "FakeReceipt";

        public static readonly Permission Permission = new("SubmitFakeReceipts", LocalizationSource.Create("Submit fake receipts"));

        private readonly string _allowed;

        public FakeKind(string allowed)
        {
            _allowed = allowed;
        }

        public AISuggestionContext Asked { get; private set; }

        public override string Name => KindName;

        public override LocalizationSource DisplayName => null;

        public override string SubjectKind => "ExpenseReport";

        public override string ToolDescription => "Reads a receipt.";

        public override Permission ToolPermission => Permission;

        public override Task<bool> CanSuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
        {
            Asked = context;

            return Task.FromResult(context.SubjectId == _allowed);
        }

        public override Task<AISuggestionResult> SuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public override Task<AISuggestionApplyResult> AcceptAsync(AISuggestion suggestion, ClaimsPrincipal user, string text, CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public override IDictionary<string, object> GetSubjectRoute(RecordRef subject)
            => null;
    }
}
