using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.AISuggestions;

/// <summary>
/// The access rule of the AI suggestion tools: a signed-in caller who may ask about the record the call names, with the
/// check the record's page makes.
/// </summary>
public sealed class AISuggestionToolPolicyTests
{
    [Fact]
    public async Task AuthorizeAsync_TheKindLetsTheCallerAsk_Allows()
    {
        // Arrange
        var kind = new FakeKind(allowed: "report-1");
        var policy = new AISuggestionToolPolicy<FakeKind>(kind);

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
        var policy = new AISuggestionToolPolicy<FakeKind>(new FakeKind(allowed: "report-1"));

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
        var policy = new AISuggestionToolPolicy<FakeKind>(kind);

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
        var policy = new AISuggestionToolPolicy<FakeKind>(kind);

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
        var policy = new AISuggestionToolPolicy<FakeKind>(kind);

        // Act
        await policy.AuthorizeAsync(CreateContext(SignedIn(), new() { ["id"] = "report-1", ["receiptText"] = "Taxi 24.00" }), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Taxi 24.00", kind.Asked.Values["receiptText"]);
        Assert.False(kind.Asked.Values.ContainsKey("id"));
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
