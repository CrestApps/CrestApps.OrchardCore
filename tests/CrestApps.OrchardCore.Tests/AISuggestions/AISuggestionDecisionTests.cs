using OrchardCore.Security.Permissions;
using System.Security.Claims;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Controllers;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Doubles;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Tests.AISuggestions;

/// <summary>
/// A suggestion is applied once: Accept and Undo check its stored state first, under its lock, so a second click, or an
/// Accept on a suggestion that was rejected, changes nothing (review 4939674038). Asking for one needs a permission of its
/// own, as every request calls a model.
/// </summary>
public sealed class AISuggestionDecisionTests
{
    private const string SuggestionId = "suggestion-1";

    [Fact]
    public async Task Accept_Twice_AppliesOnce()
    {
        // Arrange
        var harness = new Harness(AISuggestionStatus.Pending);

        // Act
        await harness.Controller().Accept(SuggestionId, null);
        await harness.Controller().Accept(SuggestionId, null);

        // Assert
        Assert.Equal(1, harness.Kind.Accepted);
        Assert.Equal(AISuggestionStatus.Accepted, harness.Status);
        Assert.Contains(harness.Notifier.Entries, entry => entry.Type == NotifyType.Warning);
    }

    [Fact]
    public async Task Accept_ARejectedSuggestion_AppliesNothing()
    {
        // Arrange
        var harness = new Harness(AISuggestionStatus.Rejected);

        // Act
        var result = await harness.Controller().Accept(SuggestionId, null);

        // Assert
        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(0, harness.Kind.Accepted);
        Assert.Equal(AISuggestionStatus.Rejected, harness.Status);
    }

    [Fact]
    public async Task Undo_Twice_UndoesOnce()
    {
        // Arrange
        var harness = new Harness(AISuggestionStatus.Accepted);

        // Act
        await harness.Controller().Undo(SuggestionId);
        await harness.Controller().Undo(SuggestionId);

        // Assert
        Assert.Equal(1, harness.Kind.Undone);
        Assert.Equal(AISuggestionStatus.Undone, harness.Status);
    }

    [Fact]
    public async Task Accept_WhenTheDecisionFails_SavesNothing()
    {
        // Arrange: the service refuses the decision after the kind applied it.
        var harness = new Harness(AISuggestionStatus.Pending) { RefuseDecisions = true };

        // Act
        await harness.Controller().Accept(SuggestionId, null);

        // Assert: what the kind changed is not saved.
        harness.Session.Verify(session => session.CancelAsync(), Times.Once);
        harness.Session.Verify(session => session.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal(AISuggestionStatus.Pending, harness.Status);
    }

    [Fact]
    public async Task Suggest_WithoutTheRightToAsk_IsRefusedBeforeTheKindIsAsked()
    {
        // Arrange: a person who may decide every suggestion, but not ask for one.
        var harness = new Harness(AISuggestionStatus.Pending);

        // Act
        var result = await harness.Controller().Suggest(CountingKind.TheName, "thing-1", null);

        // Assert
        Assert.IsType<ForbidResult>(result);
        Assert.Equal(0, harness.Kind.Suggested);
    }

    [Fact]
    public async Task Suggest_WithTheRightToAsk_AsksTheKind()
    {
        // Arrange
        var harness = new Harness(AISuggestionStatus.Pending) { Grants = [AISuggestionsPermissions.RequestAISuggestions] };

        // Act
        await harness.Controller().Suggest(CountingKind.TheName, "thing-1", null);

        // Assert
        Assert.Equal(1, harness.Kind.Suggested);
    }

    // The controller over a suggestion stored as the database keeps it: each read is a fresh copy of what was saved.
    private sealed class Harness
    {
        private readonly KeyedDistributedLock _locks = new();

        public Harness(AISuggestionStatus status)
        {
            Status = status;
        }

        public AISuggestionStatus Status { get; private set; }

        public bool RefuseDecisions { get; init; }

        public Permission[] Grants { get; init; } = [AISuggestionsPermissions.ManageAISuggestions];

        public CountingKind Kind { get; } = new();

        public RecordingNotifier Notifier { get; } = new();

        public Mock<global::YesSql.ISession> Session { get; } = new();

        public AISuggestionsController Controller()
        {
            var suggestions = new Mock<IAISuggestionService>();
            suggestions
                .Setup(service => service.FindAsync(SuggestionId, It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => new AISuggestion { ItemId = SuggestionId, Kind = CountingKind.TheName, UserId = "pat-id", Status = Status, Text = "Suggested." });
            suggestions
                .Setup(service => service.DecideAsync(SuggestionId, It.IsAny<AISuggestionDecision>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((string id, AISuggestionDecision decision, CancellationToken _) =>
                {
                    if (RefuseDecisions || !DefaultAISuggestionService.CanMove(Status, decision.Status))
                    {
                        return AISuggestionResult.Fail("The suggestion can't move there.");
                    }

                    Status = decision.Status;

                    return new AISuggestionResult { Suggestion = new AISuggestion { ItemId = id, Status = Status } };
                });

            return new AISuggestionsController(
                suggestions.Object,
                store: null,
                new AISuggestionAccess(TestSecurity.Granting(Grants)),
                [Kind],
                userManager: null,
                Notifier,
                _locks,
                Session.Object,
                new EchoHtmlLocalizer<AISuggestionsController>(),
                RecipeRoundTrip.Localizer<AISuggestionsController>())
            {
                ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = TestSecurity.User("pat") } },
            };
        }
    }

    // A kind that counts what it applied and undid.
    private sealed class CountingKind : AISuggestionKindBase
    {
        public const string TheName = "counting";

        public int Accepted { get; private set; }

        public int Undone { get; private set; }

        public int Suggested { get; private set; }

        public override string Name => TheName;

        public override LocalizationSource DisplayName => LocalizationSource.Create<CountingKind>("Counting");

        public override string SubjectKind => "Thing";

        public override string ToolDescription => "Counts.";

        public override Task<AISuggestionResult> SuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
        {
            Suggested++;

            return Task.FromResult(AISuggestionResult.Fail("Not used."));
        }

        public override Task<bool> CanSuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public override Permission ToolPermission => AISuggestionsPermissions.ManageAISuggestions;

        public override Task<AISuggestionApplyResult> AcceptAsync(AISuggestion suggestion, ClaimsPrincipal user, string text, CancellationToken cancellationToken = default)
        {
            Accepted++;

            return Task.FromResult(new AISuggestionApplyResult());
        }

        public override Task<string> UndoAsync(AISuggestion suggestion, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        {
            Undone++;

            return Task.FromResult<string>(null);
        }

        public override IDictionary<string, object> GetSubjectRoute(RecordRef subject)
            => null;
    }
}
