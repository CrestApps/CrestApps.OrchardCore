using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Credentials;
using CrestApps.OrchardCore.Learning.Credentials.AITools;
using CrestApps.OrchardCore.Learning.Credentials.Models;
using CrestApps.OrchardCore.Learning.Credentials.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Tests.Learning.Credentials;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Contents;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;
using CredentialsToolsStartup = CrestApps.OrchardCore.Learning.Credentials.AIToolsStartup;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Credentials;

/// <summary>
/// The digital credential AI tools act as the credential pages do: awards are read, given and revoked with the pages'
/// permissions through the award service, a review revokes only the credential its enrollment earned, a visitor verifies
/// a code and sees no more than the public page, a learner sees and changes only their own credentials, and a
/// definition is saved through its editor's rules.
/// </summary>
public sealed class CredentialToolsTests
{
    private static readonly CredentialAwardRule _courseRule = new() { Kind = CredentialsConstants.RuleKinds.CourseCompleted, TargetId = "safety" };
    private static readonly string _award = LearningCredentialsPermissions.AwardCredentials.Name;
    private static readonly string _view = LearningCredentialsPermissions.ViewCredentialAwards.Name;
    private static readonly string _learner = LearningPermissions.AccessLearning.Name;

    internal static readonly (string Name, bool RequiresApproval, Func<AIFunction> Create)[] Tools =
    [
        (ListCredentialAwardsTool.TheName, false, () => new ListCredentialAwardsTool()),
        (GetCredentialAwardTool.TheName, false, () => new GetCredentialAwardTool()),
        (AwardCredentialTool.TheName, true, () => new AwardCredentialTool()),
        (RevokeCredentialAwardTool.TheName, true, () => new RevokeCredentialAwardTool()),
        (SaveCredentialDefinitionTool.TheName, false, () => new SaveCredentialDefinitionTool()),
        (VerifyCredentialTool.TheName, false, () => new VerifyCredentialTool()),
        (ListMyCredentialsTool.TheName, false, () => new ListMyCredentialsTool()),
        (SetMyCredentialNameVisibilityTool.TheName, true, () => new SetMyCredentialNameVisibilityTool()),
    ];

    public static TheoryData<string> AdminToolNames
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var (name, _, _) in Tools.Take(5))
            {
                data.Add(name);
            }

            return data;
        }
    }

    public static TheoryData<string, bool> AllTools
    {
        get
        {
            var data = new TheoryData<string, bool>();

            foreach (var (name, approval, _) in Tools)
            {
                data.Add(name, approval);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(AdminToolNames))]
    public async Task AdminTool_RefusesSomeoneNotSignedIn_OrWithoutThePagesPermission_AndChangesNothing(string toolName)
    {
        // Arrange
        var contentManager = new Mock<IContentManager>();
        await using var h = await CreateAsync(contentManager);
        h.Definitions.Add("forklift", _courseRule);
        var given = await h.AwardAsync(new CredentialAwardRequest { DefinitionId = "forklift", UserId = "ann", RuleKind = CredentialsConstants.RuleKinds.Manual, Actor = "admin" });
        var tool = Tools.Single(candidate => candidate.Name == toolName).Create();
        var arguments = new Dictionary<string, object>
        {
            ["awardId"] = given.Award.ItemId,
            ["credential"] = "forklift",
            ["person"] = "bob",
            ["reason"] = "Because",
            ["title"] = "New badge",
            ["description"] = "States something.",
            ["criteria"] = "Did something.",
        };

        // Act
        var anonymous = await InvokeAsync(h.Inner.Harness, tool, Anonymous, arguments);
        var lacking = await InvokeAsync(h.Inner.Harness, tool, User("eve", _learner), arguments);
        var ann = Assert.Single(await h.AwardsAsync("ann"));

        // Assert
        Assert.Equal(LearningToolBase.SignInRequired, anonymous);
        Assert.StartsWith("Nothing was", Assert.IsType<string>(lacking), StringComparison.Ordinal);
        Assert.False(ann.IsRevoked);
        Assert.Empty(await h.AwardsAsync("bob"));
        contentManager.Verify(manager => manager.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>()), Times.Never());
    }

    [Fact]
    public async Task AwardListGetAndRevoke_GiveAndTakeBackACredential_WithThePagesRules()
    {
        // Arrange
        await using var h = await CreateAsync();
        h.Definitions.Add("forklift", _courseRule);
        var admin = User("admin", _award);

        // Act
        var awarded = Parse(await InvokeAsync(h.Inner.Harness, new AwardCredentialTool(), admin, new() { ["credential"] = "Forklift operator", ["person"] = "ann", ["reason"] = "Passed the practical" }));
        var again = Parse(await InvokeAsync(h.Inner.Harness, new AwardCredentialTool(), admin, new() { ["credential"] = "forklift", ["person"] = "ann", ["reason"] = "Twice" }));
        var awardId = awarded.GetProperty("award").GetProperty("id").GetString();
        var listed = Parse(await InvokeAsync(h.Inner.Harness, new ListCredentialAwardsTool(), User("viewer", _view), new() { ["person"] = "ann", ["status"] = "active" }));
        var read = Parse(await InvokeAsync(h.Inner.Harness, new GetCredentialAwardTool(), User("viewer", _view), new() { ["awardId"] = awardId }));
        var noReason = await InvokeAsync(h.Inner.Harness, new RevokeCredentialAwardTool(), admin, new() { ["awardId"] = awardId });
        var revoked = Parse(await InvokeAsync(h.Inner.Harness, new RevokeCredentialAwardTool(), admin, new() { ["awardId"] = awardId, ["reason"] = "Given by mistake" }));
        var stored = Assert.Single(await h.AwardsAsync("ann"));

        // Assert
        Assert.Equal("The credential was awarded.", awarded.GetProperty("message").GetString());
        Assert.StartsWith("The person already holds", again.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(1, listed.GetProperty("total").GetInt32());
        Assert.Equal("Name of ann", read.GetProperty("award").GetProperty("recipient").GetString());
        Assert.Equal("Passed the practical", read.GetProperty("award").GetProperty("awardReason").GetString());
        Assert.Equal("Valid", read.GetProperty("verification").GetString());
        Assert.DoesNotContain("eyJ", read.GetRawText(), StringComparison.Ordinal);
        Assert.Equal("Nothing was revoked: Say why the credential is revoked.", noReason);
        Assert.StartsWith("The credential was revoked", revoked.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.True(stored.IsRevoked);
        Assert.Equal("Given by mistake", stored.RevokedReason);
        Assert.Equal("admin", stored.RevokedBy);
    }

    [Fact]
    public async Task RevokeCredentialAward_FromAReview_RevokesOnlyTheCredentialTheEnrollmentEarned_WhileUnderReview()
    {
        // Arrange
        await using var h = await CreateAsync();
        h.Definitions.Add("forklift", _courseRule);
        var enrollment = await h.CompleteCourseAsync("ann");
        await h.RunQueuedAsync();
        var manual = await h.AwardAsync(new CredentialAwardRequest { DefinitionId = "forklift", UserId = "bob", RuleKind = CredentialsConstants.RuleKinds.Manual, Actor = "admin" });
        var manager = User("manager", LearningPermissions.ManageEnrollments.Name);

        // Act
        var notUnderReview = await InvokeAsync(h.Inner.Harness, new RevokeCredentialAwardTool(), manager, new() { ["enrollmentId"] = enrollment.ItemId });
        await h.RunAsync(async services =>
        {
            var store = services.GetRequiredService<EnrollmentStore>();
            var stored = await store.FindByIdAsync(enrollment.ItemId);
            stored.Review = new EnrollmentReview { Reason = "ScoreChanged", FlaggedUtc = LearningTestHarness.Now };
            await store.SaveAsync(stored);
        });
        var otherAward = await InvokeAsync(h.Inner.Harness, new RevokeCredentialAwardTool(), manager, new() { ["enrollmentId"] = enrollment.ItemId, ["awardId"] = manual.Award.ItemId });
        var revoked = Parse(await InvokeAsync(h.Inner.Harness, new RevokeCredentialAwardTool(), manager, new() { ["enrollmentId"] = enrollment.Number }));
        var withoutEnrollment = await InvokeAsync(h.Inner.Harness, new RevokeCredentialAwardTool(), manager, new() { ["awardId"] = manual.Award.ItemId, ["reason"] = "x" });
        var ann = Assert.Single(await h.AwardsAsync("ann"));

        // Assert
        Assert.Equal("Nothing was revoked: the enrollment is not under review.", notUnderReview);
        Assert.Equal("Nothing was revoked: this award was not earned by this enrollment's completion.", otherAward);
        Assert.StartsWith("The credential is revoked", revoked.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.True(ann.IsRevoked);
        Assert.Contains(enrollment.Number, ann.RevokedReason, StringComparison.Ordinal);
        Assert.Equal(LearningToolBase.Denied(LearningCredentialsPermissions.AwardCredentials), withoutEnrollment);
        Assert.False(Assert.Single(await h.AwardsAsync("bob")).IsRevoked);
    }

    [Fact]
    public async Task VerifyCredential_ForAVisitor_ShowsThePublicPage_AndTheNameOnlyWhenTheLearnerChoseToShowIt()
    {
        // Arrange
        await using var h = await CreateAsync();
        h.Definitions.Add("forklift", _courseRule);
        var given = await h.AwardAsync(new CredentialAwardRequest { DefinitionId = "forklift", UserId = "ann", RuleKind = CredentialsConstants.RuleKinds.Manual, Actor = "admin" });
        var code = given.Award.PublicId;

        // Act
        var hidden = Parse(await InvokeAsync(h.Inner.Harness, new VerifyCredentialTool(), Anonymous, new() { ["code"] = code }));
        var mineHidden = Parse(await InvokeAsync(h.Inner.Harness, new ListMyCredentialsTool(), User("ann", _learner)));
        var bobChanges = await InvokeAsync(h.Inner.Harness, new SetMyCredentialNameVisibilityTool(), User("bob", _learner), new() { ["credentialId"] = given.Award.ItemId, ["showName"] = true });
        var shown = Parse(await InvokeAsync(h.Inner.Harness, new SetMyCredentialNameVisibilityTool(), User("ann", _learner), new() { ["credentialId"] = given.Award.ItemId, ["showName"] = true }));
        var byLink = Parse(await InvokeAsync(h.Inner.Harness, new VerifyCredentialTool(), Anonymous, new() { ["code"] = $"{CredentialTestHarness.BaseUrl}/learning/credentials/verify/{code}" }));
        var unknown = await InvokeAsync(h.Inner.Harness, new VerifyCredentialTool(), Anonymous, new() { ["code"] = "nope" });
        var bobList = await InvokeAsync(h.Inner.Harness, new ListMyCredentialsTool(), User("bob", _learner));

        // Assert
        Assert.Equal("Valid", hidden.GetProperty("outcome").GetString());
        Assert.True(hidden.GetProperty("signatureValid").GetBoolean());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, hidden.GetProperty("recipient").ValueKind);
        Assert.Equal("Forklift operator", hidden.GetProperty("credential").GetString());
        var entry = Assert.Single(mineHidden.GetProperty("credentials").EnumerateArray());
        Assert.False(entry.GetProperty("showsName").GetBoolean());
        Assert.EndsWith(code, entry.GetProperty("shareLink").GetString(), StringComparison.Ordinal);
        Assert.Equal("Nothing was changed: the learner holds no credential with this id.", bobChanges);
        Assert.True(shown.GetProperty("showsName").GetBoolean());
        Assert.Equal("Name of ann", byLink.GetProperty("recipient").GetString());
        Assert.StartsWith("Nothing was found", Assert.IsType<string>(unknown), StringComparison.Ordinal);
        Assert.Equal("The learner holds no digital credential yet.", bobList);
    }

    [Fact]
    public async Task SaveCredentialDefinition_AppliesTheEditorsRules_AndPublishesTheDefinition()
    {
        // Arrange
        ContentItem created = null;
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.NewAsync(CredentialsConstants.ContentTypes.CredentialDefinition)).ReturnsAsync(() => new ContentItem { ContentItemId = "new-badge", ContentType = CredentialsConstants.ContentTypes.CredentialDefinition });
        contentManager.Setup(manager => manager.CreateAsync(It.IsAny<ContentItem>(), It.IsAny<VersionOptions>())).Callback<ContentItem, VersionOptions>((item, _) => created = item).ReturnsAsync(true);
        contentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(new ContentValidateResult());
        contentManager.Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>())).ReturnsAsync(true);
        await using var h = await CreateAsync(contentManager);
        var admin = User("admin", LearningCredentialsPermissions.ManageCredentialDefinitions.Name);

        // Act
        var noTitle = await InvokeAsync(h.Inner.Harness, new SaveCredentialDefinitionTool(), admin, new() { ["description"] = "x" });
        var noCriteria = await InvokeAsync(h.Inner.Harness, new SaveCredentialDefinitionTool(), admin, new() { ["title"] = "Safety badge", ["description"] = "Works safely." });
        var badRule = await InvokeAsync(h.Inner.Harness, new SaveCredentialDefinitionTool(), admin, new() { ["title"] = "Safety badge", ["description"] = "Works safely.", ["criteria"] = "Completed the course.", ["rules"] = Json("""[{ "kind": "CourseCompleted", "target": "Cooking" }]""") });
        var saved = Parse(await InvokeAsync(h.Inner.Harness, new SaveCredentialDefinitionTool(), admin, new()
        {
            ["title"] = "Safety badge",
            ["description"] = "Works safely.",
            ["criteria"] = "Completed the course.",
            ["achievementType"] = "Badge",
            ["tags"] = new[] { "safety", "site" },
            ["validityMonths"] = 24,
            ["rules"] = Json("""[{ "kind": "CourseCompleted", "target": "Safety course" }]"""),
            ["alignments"] = Json("""[{ "name": "ISO 45001", "url": "https://www.iso.org/standard/63787.html" }]"""),
        }));

        // Assert
        Assert.Equal("Nothing was saved: a new credential needs a title.", noTitle);
        Assert.Contains("The criteria are required", Assert.IsType<string>(noCriteria), StringComparison.Ordinal);
        Assert.Equal("Nothing was saved: No single target of the rule CourseCompleted is 'Cooking'.", badRule);
        Assert.Equal("new-badge", saved.GetProperty("definitionId").GetString());
        var part = created.Get<CredentialDefinitionPart>(nameof(CredentialDefinitionPart));
        Assert.Equal("Safety badge", created.DisplayText);
        Assert.Equal("Works safely.", part.Description);
        Assert.Equal(24, part.ValidityMonths);
        Assert.Equal(new[] { "safety", "site" }, part.Tags);
        Assert.Equal("safety", Assert.Single(part.Rules).TargetId);
        Assert.Equal("ISO 45001", Assert.Single(part.Alignments).TargetName);
        contentManager.Verify(manager => manager.PublishAsync(created), Times.Once());
        Assert.True(saved.GetProperty("published").GetBoolean());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SaveCredentialDefinition_ForAnExistingOne_PublishesOnlyWhenItHasNoOtherUnpublishedChanges(bool hasPendingDraft)
    {
        // Arrange
        var live = Definition("live", published: true);
        var latest = hasPendingDraft ? Definition("draft", published: false) : live;
        var contentManager = new Mock<IContentManager>();
        contentManager.Setup(manager => manager.GetAsync("badge", It.IsAny<VersionOptions>())).ReturnsAsync((string _, VersionOptions options) => options.IsPublished ? live : latest);
        contentManager.Setup(manager => manager.ValidateAsync(It.IsAny<ContentItem>())).ReturnsAsync(new ContentValidateResult());
        contentManager.Setup(manager => manager.PublishAsync(It.IsAny<ContentItem>())).ReturnsAsync(true);
        await using var h = await CreateAsync(contentManager);
        var admin = User("admin", LearningCredentialsPermissions.ManageCredentialDefinitions.Name, CommonPermissions.PublishContent.Name);

        // Act
        var saved = Parse(await InvokeAsync(h.Inner.Harness, new SaveCredentialDefinitionTool(), admin, new() { ["definitionId"] = "badge", ["validityMonths"] = 12 }));

        // Assert
        Assert.Equal(!hasPendingDraft, saved.GetProperty("published").GetBoolean());
        Assert.Equal(12, latest.Get<CredentialDefinitionPart>(nameof(CredentialDefinitionPart)).ValidityMonths);
        contentManager.Verify(manager => manager.PublishAsync(It.IsAny<ContentItem>()), hasPendingDraft ? Times.Never() : Times.Once());
        contentManager.Verify(manager => manager.SaveDraftAsync(latest), hasPendingDraft ? Times.Once() : Times.Never());

        static ContentItem Definition(string versionId, bool published)
        {
            var item = new ContentItem
            {
                ContentItemId = "badge",
                ContentItemVersionId = versionId,
                ContentType = CredentialsConstants.ContentTypes.CredentialDefinition,
                DisplayText = "Safety badge",
                Published = published,
                Latest = true,
            };

            item.Alter<CredentialDefinitionPart>(part =>
            {
                part.Description = "Works safely.";
                part.Criteria = "Completed the course.";
                part.AchievementType = "Badge";
            });

            return item;
        }
    }

    [Theory]
    [MemberData(nameof(AllTools))]
    public void Tool_IsRegisteredWithItsTextsAndApproval_OnTheDigitalCredentialsFeature(string toolName, bool requiresApproval)
    {
        // Act
        var tools = GetTools(typeof(CredentialsToolsStartup));
        var (feature, required) = GetFeatures(typeof(CredentialsToolsStartup));

        // Assert
        Assert.True(tools.TryGetValue(toolName, out var tool), $"The tool '{toolName}' is not registered.");
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Learning", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(requiresApproval, tool.RequiresApproval);
        Assert.Equal(toolName, Tools.Single(candidate => candidate.Name == toolName).Create().Name);
        Assert.Equal(CredentialsConstants.Features.DigitalCredentials, feature);
        Assert.Contains(AIFeatureIds.Agent, required);
        Assert.Equal(8, tools.Count);
    }

    private static async Task<CredentialTestHarness> CreateAsync(Mock<IContentManager> contentManager = null)
    {
        var ruleKind = new Mock<ICredentialRuleKind>();
        ruleKind.SetupGet(kind => kind.Kind).Returns(CredentialsConstants.RuleKinds.CourseCompleted);
        ruleKind.SetupGet(kind => kind.DisplayName).Returns(new LocalizedString("Course completed", "Course completed"));
        ruleKind.Setup(kind => kind.ListTargetsAsync(It.IsAny<CancellationToken>())).ReturnsAsync([new CredentialRuleTarget("safety", "Safety course")]);

        return await CredentialTestHarness.CreateAsync(services =>
        {
            var people = AddToolServices(services);
            people.Set("ann", "Ann Lee", "ann@contoso.com");
            people.Set("bob", "Bob Ray", "bob@contoso.com");
            services.RemoveAll<LearnerUserLookup>();
            services.AddScoped<LearnerUserLookup, NamedUsers>();
            services.AddSingleton(ruleKind.Object);
            services.AddScoped<CredentialAwardsAdmin>();
            services.AddScoped<CredentialVerificationPage>();
            services.AddScoped<LearnerCredentials>();
            services.AddScoped<CredentialDefinitionEditor>();
            services.TryAddSingleton(Mock.Of<IContentDefinitionManager>());
            services.AddScoped<CourseContentSaver>();

            if (contentManager is not null)
            {
                services.RemoveAll<IContentManager>();
                services.AddSingleton(contentManager.Object);
            }
        });
    }

    private static System.Text.Json.JsonElement Json(string json)
        => System.Text.Json.JsonElement.Parse(json);

    // The site's users by user name: ann and bob.
    private sealed class NamedUsers : LearnerUserLookup
    {
        public NamedUsers()
            : base(null, null)
        {
        }

        public override Task<string> FindUserIdAsync(string userName)
            => Task.FromResult(userName is "ann" or "bob" ? userName : null);

        public override Task<IDictionary<string, string>> GetUserNamesAsync(IEnumerable<string> userIds)
            => Task.FromResult<IDictionary<string, string>>(userIds.Where(id => id is not null).Distinct().ToDictionary(id => id, id => id));
    }
}
