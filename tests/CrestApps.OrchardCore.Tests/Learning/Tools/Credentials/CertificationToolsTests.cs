using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Learning;
using CrestApps.OrchardCore.Learning.Assessments;
using CertificationsAgentStartup = CrestApps.OrchardCore.Learning.Certifications.AIAgentStartup;
using CertificationsToolsStartup = CrestApps.OrchardCore.Learning.Certifications.AIToolsStartup;
using CompetenciesToolsStartup = CrestApps.OrchardCore.Learning.Certifications.CompetenciesAIToolsStartup;
using CrestApps.OrchardCore.Learning.Certifications;
using CrestApps.OrchardCore.Learning.Certifications.AITools;
using CrestApps.OrchardCore.Learning.Certifications.Core;
using CrestApps.OrchardCore.Learning.Certifications.Core.Services;
using CrestApps.OrchardCore.Learning.Certifications.Models;
using CrestApps.OrchardCore.Learning.Certifications.Services;
using CrestApps.OrchardCore.Learning.Core.AI;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Services;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Tests.Learning.Certifications;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Records;
using YesSql;
using YesSql.Sql;
using static CrestApps.OrchardCore.Tests.Learning.Tools.LearningToolTestKit;

namespace CrestApps.OrchardCore.Tests.Learning.Tools.Credentials;

/// <summary>
/// The Certifications AI tools act as the Certifications pages do: for a signed-in caller with the page's permission,
/// through the path, credit and review services, and the learner's tools only for the learner. The
/// <c>educationCreditType</c> kind checks, saves and refuses to delete a type in use through the credit services.
/// </summary>
public sealed class CertificationToolsTests
{
    private static readonly string _manageSkills = SkillsPermissions.ManageSkills.Name;
    private static readonly string _manageEnrollments = LearningPermissions.ManageEnrollments.Name;
    private static readonly string _review = LearningCertificationsPermissions.ReviewExternalLearning.Name;

    internal static readonly (string Name, bool RequiresApproval, Func<AIFunction> Create)[] Tools =
    [
        (ListCertificationPathsTool.TheName, false, () => new ListCertificationPathsTool()),
        (ListCertificationPathPeopleTool.TheName, false, () => new ListCertificationPathPeopleTool()),
        (SaveCertificationPathTool.TheName, false, () => new SaveCertificationPathTool()),
        (StartCertificationPathForUserTool.TheName, true, () => new StartCertificationPathForUserTool()),
        (RecheckCertificationPathTool.TheName, true, () => new RecheckCertificationPathTool()),
        (ListExternalLearningTool.TheName, false, () => new ListExternalLearningTool()),
        (ReviewExternalLearningTool.TheName, false, () => new ReviewExternalLearningTool()),
        (ReverseEnrollmentCreditsTool.TheName, true, () => new ReverseEnrollmentCreditsTool()),
        (RevokeCertificateFromReviewTool.TheName, true, () => new RevokeCertificateFromReviewTool()),
        (ListMyCertificationsTool.TheName, false, () => new ListMyCertificationsTool()),
        (GetMyEducationCreditsTool.TheName, false, () => new GetMyEducationCreditsTool()),
        (SubmitMyExternalLearningTool.TheName, false, () => new SubmitMyExternalLearningTool()),
    ];

    public static TheoryData<string> AdminToolNames
    {
        get
        {
            var data = new TheoryData<string>();

            foreach (var (name, _, _) in Tools.Take(9))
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
        await using var h = await CreateAsync();
        var path = await h.AddPathAsync();
        var enrollment = await h.Inner.EnrollAsync("ann", "safety");
        var tool = Tools.Single(candidate => candidate.Name == toolName).Create();
        var arguments = new Dictionary<string, object>
        {
            ["path"] = path.ItemId,
            ["certification"] = "Workplace Safety",
            ["person"] = "ann",
            ["enrollmentId"] = enrollment.ItemId,
            ["id"] = "nope",
            ["decision"] = "accept",
            ["enabled"] = false,
        };

        // Act
        var anonymous = await InvokeAsync(h.Inner.Harness, tool, Anonymous, arguments);
        var lacking = await InvokeAsync(h.Inner.Harness, tool, User("eve"), arguments);
        var progress = await h.ProgressAsync(path.ItemId, "ann");
        var stored = await h.RunAsync(services => services.GetRequiredService<ICertificationPathService>().FindByIdAsync(path.ItemId));

        // Assert
        Assert.Equal(LearningToolBase.SignInRequired, anonymous);
        Assert.StartsWith("Nothing was", Assert.IsType<string>(lacking), StringComparison.Ordinal);
        Assert.Null(progress);
        Assert.True(stored.Enabled);
    }

    [Fact]
    public async Task SaveCertificationPath_SetsTheRequirementsThroughTheEditorRules_AndListCertificationPathsShowsThem()
    {
        // Arrange
        await using var h = await CreateAsync();
        var path = await h.AddPathAsync();
        await AddCreditTypeAsync(h, "CPD hours");
        var admin = User("admin", _manageSkills);

        // Act
        var saved = Parse(await InvokeAsync(h.Inner.Harness, new SaveCertificationPathTool(), admin, new()
        {
            ["certification"] = "Workplace Safety",
            ["join"] = "Any",
            ["requirements"] = JsonRequirements("""[{ "kind": "CourseCompleted", "target": "Safety course" }, { "kind": "CreditsEarned", "target": "CPD hours", "credits": 5 }]"""),
            ["renewalWindowDays"] = 30,
        }));
        var listed = Parse(await InvokeAsync(h.Inner.Harness, new ListCertificationPathsTool(), User("viewer", LearningPermissions.ViewEnrollments.Name)));
        var stored = await h.RunAsync(services => services.GetRequiredService<ICertificationPathService>().FindByIdAsync(path.ItemId));

        // Assert
        Assert.StartsWith("The path is saved", saved.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(RequirementJoin.Any, stored.Join);
        Assert.Equal(30, stored.RenewalWindowDays);
        Assert.Equal("safety", stored.InitialRequirements[0].TargetId);
        Assert.Equal(2, stored.InitialRequirements.Count);
        Assert.Equal(5, stored.InitialRequirements[1].MinimumGrade);
        var row = Assert.Single(listed.GetProperty("paths").EnumerateArray());
        Assert.Equal("Workplace Safety", row.GetProperty("certification").GetString());
        Assert.Equal(5, row.GetProperty("requirements")[1].GetProperty("credits").GetDecimal());
    }

    [Fact]
    public async Task SaveCertificationPath_RefusesRenewalOfACertificationThatNeverExpires_AndAnUnknownTarget()
    {
        // Arrange
        await using var h = await CreateAsync();
        var path = await h.AddPathAsync();
        await h.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<ICertificationManager>();
            var certification = await manager.FindByIdAsync(path.CertificationId);
            certification.ValidityMonths = null;
            await manager.UpdateAsync(certification);
        });
        var admin = User("admin", _manageSkills);

        // Act
        var renewal = await InvokeAsync(h.Inner.Harness, new SaveCertificationPathTool(), admin, new()
        {
            ["certification"] = path.CertificationId,
            ["renewalRequirements"] = JsonRequirements("""[{ "kind": "CourseCompleted", "target": "safety" }]"""),
        });
        var unknown = await InvokeAsync(h.Inner.Harness, new SaveCertificationPathTool(), admin, new()
        {
            ["certification"] = "Workplace Safety",
            ["requirements"] = JsonRequirements("""[{ "kind": "CourseCompleted", "target": "Cooking" }]"""),
        });
        var stored = await h.RunAsync(services => services.GetRequiredService<ICertificationPathService>().FindByIdAsync(path.ItemId));

        // Assert
        Assert.Contains("never expires has no renewal", Assert.IsType<string>(renewal), StringComparison.Ordinal);
        Assert.StartsWith("Nothing was saved: No single course is 'Cooking'.", Assert.IsType<string>(unknown), StringComparison.Ordinal);
        Assert.Empty(stored.RenewalRequirements);
        Assert.Equal(2, stored.InitialRequirements.Count);
    }

    [Fact]
    public async Task SaveCertificationPath_RefusedChange_IsNotSavedByALaterChangeInTheSameMessage()
    {
        // Arrange
        await using var h = await CreateAsync();
        var path = await h.AddPathAsync();
        var admin = User("admin", _manageSkills);

        // Act: both calls run in one scope, as the tool calls of one chat message do.
        var (refused, saved) = await h.RunAsync(async services =>
        {
            services.GetRequiredService<TestUserAccessor>().User = admin;

            var first = await new SaveCertificationPathTool().InvokeAsync(new AIFunctionArguments { ["certification"] = path.CertificationId, ["join"] = "Any", ["referenceDate"] = "FixedDate", ["fixedMonth"] = 13, Services = services }, TestContext.Current.CancellationToken);
            var second = await new SaveCertificationPathTool().InvokeAsync(new AIFunctionArguments { ["certification"] = path.CertificationId, ["fixedMonth"] = 6, ["gracePeriodDays"] = 7, Services = services }, TestContext.Current.CancellationToken);

            return (first, second);
        });
        var stored = await h.RunAsync(services => services.GetRequiredService<ICertificationPathService>().FindByIdAsync(path.ItemId));

        // Assert
        Assert.StartsWith("Nothing was saved: Choose the month and day", Assert.IsType<string>(refused), StringComparison.Ordinal);
        Assert.StartsWith("The path is saved", Parse(saved).GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal((path.Join, path.ReferenceDate, 7), (stored.Join, stored.ReferenceDate, stored.GracePeriodDays));
    }

    [Fact]
    public async Task StartAndRecheckCertificationPath_PutAPersonOnThePath_AndListCertificationPathPeopleShowsThem()
    {
        // Arrange
        await using var h = await CreateAsync();
        var path = await h.AddPathAsync();
        var manager = User("manager", _manageEnrollments);

        // Act
        var started = Parse(await InvokeAsync(h.Inner.Harness, new StartCertificationPathForUserTool(), manager, new() { ["path"] = "Workplace Safety", ["person"] = "ann@contoso.com" }));
        var people = Parse(await InvokeAsync(h.Inner.Harness, new ListCertificationPathPeopleTool(), manager, new() { ["path"] = path.ItemId, ["state"] = "InProgress" }));
        var rechecked = Parse(await InvokeAsync(h.Inner.Harness, new RecheckCertificationPathTool(), manager, new() { ["path"] = path.ItemId, ["person"] = "ann" }));
        var progress = await h.ProgressAsync(path.ItemId, "ann");

        // Assert
        Assert.Equal("'ann' is on the path.", started.GetProperty("message").GetString());
        Assert.Equal(CertificationPathState.InProgress, progress.State);
        Assert.Equal("Ann Lee", Assert.Single(people.GetProperty("people").EnumerateArray()).GetProperty("person").GetString());
        Assert.Equal("Checked again: nothing new to issue.", rechecked.GetProperty("message").GetString());
    }

    [Fact]
    public async Task RevokeCertificateFromReview_RevokesTheCertificateRestingOnTheEnrollment_OnlyWhileItIsUnderReview()
    {
        // Arrange
        await using var h = await CreateAsync();
        await h.AddPathAsync();
        await h.CompleteCourseAsync("ann", "safety");
        await h.PassQuizAsync("ann");
        var record = Assert.Single(await h.RecordsAsync("ann"));
        var safety = Assert.Single(await h.EnrollmentsAsync("ann", "safety"));
        var manager = User("manager", _manageEnrollments);

        // Act
        var notUnderReview = await InvokeAsync(h.Inner.Harness, new RevokeCertificateFromReviewTool(), manager, new() { ["enrollmentId"] = safety.Number });
        await FlagAsync(h, safety.ItemId);
        var revoked = Parse(await InvokeAsync(h.Inner.Harness, new RevokeCertificateFromReviewTool(), manager, new() { ["enrollmentId"] = safety.Number }));
        var stored = await h.RunAsync(services => services.GetRequiredService<ICertificationRecordService>().FindByIdAsync(record.ItemId));

        // Assert
        Assert.Equal("Nothing was revoked: the enrollment is not under review.", notUnderReview);
        Assert.StartsWith("The certificate is revoked", revoked.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal(CertificationStatus.Revoked, stored.Status);
    }

    [Fact]
    public async Task ReverseEnrollmentCredits_TakesBackTheCreditsOfAnEnrollmentUnderReview_Once()
    {
        // Arrange
        await using var h = await CreateAsync();
        var type = await AddCreditTypeAsync(h, "CPD hours");
        var enrollment = await h.Inner.EnrollAsync("ann", "safety");
        await h.RunAsync(services => services.GetRequiredService<IEducationCreditService>().AwardAsync(new EducationCreditAwardRequest
        {
            UserId = "ann",
            CreditTypeId = type.ItemId,
            Amount = 3,
            EarnedOn = CertificationHarness.Today,
            Source = CertificationsConstants.CreditSources.Course,
            SourceId = enrollment.ItemId,
        }));
        await FlagAsync(h, enrollment.ItemId);
        var manager = User("manager", _manageEnrollments);

        // Act
        var reversed = Parse(await InvokeAsync(h.Inner.Harness, new ReverseEnrollmentCreditsTool(), manager, new() { ["enrollmentId"] = enrollment.ItemId }));
        var again = await InvokeAsync(h.Inner.Harness, new ReverseEnrollmentCreditsTool(), manager, new() { ["enrollmentId"] = enrollment.ItemId });
        var balances = await h.RunAsync(services => services.GetRequiredService<IEducationCreditService>().GetBalancesAsync("ann", CertificationHarness.Today));

        // Assert
        Assert.Equal(3, reversed.GetProperty("credits").GetDecimal());
        Assert.Equal("Nothing was taken back: this enrollment has no credits left to take back.", again);
        Assert.Equal(0, balances.GetValueOrDefault(type.ItemId));
    }

    [Fact]
    public async Task ExternalLearning_TheLearnerSubmits_NobodyReviewsTheirOwn_AndAnAcceptedOnePostsTheCredits()
    {
        // Arrange
        await using var h = await CreateAsync();
        var type = await AddCreditTypeAsync(h, "CPD hours");
        var ann = User("ann", _review);
        var reviewer = User("reviewer", _review);

        // Act
        var badDay = await InvokeAsync(h.Inner.Harness, new SubmitMyExternalLearningTool(), ann, new() { ["title"] = "Fire safety", ["completedOn"] = "last week", ["creditType"] = "CPD hours", ["amount"] = 2 });
        var submitted = Parse(await InvokeAsync(h.Inner.Harness, new SubmitMyExternalLearningTool(), ann, new() { ["title"] = "Fire safety", ["provider"] = "City", ["completedOn"] = "2026-10-20", ["creditType"] = "CPD hours", ["amount"] = 2 }));
        var id = submitted.GetProperty("id").GetString();
        var waiting = Parse(await InvokeAsync(h.Inner.Harness, new ListExternalLearningTool(), reviewer, new() { ["state"] = "Submitted" }));
        var own = await InvokeAsync(h.Inner.Harness, new ReviewExternalLearningTool(), ann, new() { ["id"] = id, ["decision"] = "accept" });
        var accepted = Parse(await InvokeAsync(h.Inner.Harness, new ReviewExternalLearningTool(), reviewer, new() { ["id"] = id, ["decision"] = "accept", ["note"] = "Looks good" }));
        var mine = Parse(await InvokeAsync(h.Inner.Harness, new GetMyEducationCreditsTool(), User("ann")));

        // Assert
        Assert.StartsWith("Nothing was recorded", Assert.IsType<string>(badDay), StringComparison.Ordinal);
        var row = Assert.Single(waiting.GetProperty("externalLearning").EnumerateArray());
        Assert.Equal("Ann Lee", row.GetProperty("person").GetString());
        Assert.Equal("CPD hours", row.GetProperty("creditType").GetString());
        Assert.False(row.GetProperty("hasEvidence").GetBoolean());
        Assert.Equal("Nothing was reviewed: You can't review your own external learning. Ask another reviewer.", own);
        Assert.Equal("Accepted", accepted.GetProperty("state").GetString());
        Assert.Equal(2, Assert.Single(mine.GetProperty("balances").EnumerateArray()).GetProperty("amount").GetDecimal());
        Assert.Equal("Accepted", Assert.Single(mine.GetProperty("externalLearning").EnumerateArray()).GetProperty("state").GetString());
        Assert.NotNull(type);
    }

    [Theory]
    [InlineData(50, false)]
    [InlineData(51, true)]
    public async Task GetMyEducationCredits_SaysWhenOlderEntriesAreLeftOut(int count, bool truncated)
    {
        // Arrange
        await using var h = await CreateAsync();
        var type = await AddCreditTypeAsync(h, "CPD hours");

        await h.RunAsync(async services =>
        {
            var credits = services.GetRequiredService<IEducationCreditService>();

            for (var index = 0; index < count; index++)
            {
                await credits.AwardAsync(new EducationCreditAwardRequest { UserId = "ann", CreditTypeId = type.ItemId, Amount = 1, EarnedOn = new DateOnly(2026, 1, 1).AddDays(index), Source = "test", SourceId = $"award-{index}", Actor = "test" });
            }
        });

        // Act
        var mine = Parse(await InvokeAsync(h.Inner.Harness, new GetMyEducationCreditsTool(), User("ann")));

        // Assert
        Assert.Equal(50, mine.GetProperty("entries").GetArrayLength());
        Assert.Equal(count, mine.GetProperty("totalEntries").GetInt32());
        Assert.Equal(truncated, mine.GetProperty("truncated").GetBoolean());
    }

    [Fact]
    public async Task ListMyCertifications_ShowsTheLearnersOwnCertificate_AndNobodyElses()
    {
        // Arrange
        await using var h = await CreateAsync();
        await h.AddPathAsync();
        await h.CompleteCourseAsync("ann", "safety");
        await h.PassQuizAsync("ann");

        // Act
        var ann = Parse(await InvokeAsync(h.Inner.Harness, new ListMyCertificationsTool(), User("ann")));
        var bob = await InvokeAsync(h.Inner.Harness, new ListMyCertificationsTool(), User("bob"));

        // Assert
        var certification = Assert.Single(ann.GetProperty("certifications").EnumerateArray());
        Assert.Equal("Workplace Safety", certification.GetProperty("certification").GetString());
        Assert.Equal("Certified", certification.GetProperty("state").GetString());
        Assert.Equal("The learner is on no certification path.", bob);
    }

    [Fact]
    public async Task ListMyCompetencies_ListsTheSkillsTheLearnerHolds()
    {
        // Arrange
        await using var h = await CreateAsync(services => services.AddScoped<LearnerCompetenciesPage>());
        await h.RunAsync(async services =>
        {
            var skills = services.GetRequiredService<ISkillManager>();
            var skill = await skills.NewAsync();
            skill.Name = "First aid";
            skill.Category = "Safety";
            await skills.CreateAsync(skill);
            await services.GetRequiredService<ISkillAssignmentService>().SetAsync(SkillSubject.User("ann"), [new SkillAssignmentInput { SkillId = skill.ItemId, Proficiency = 3 }], "admin");
        });

        // Act
        var ann = Parse(await InvokeAsync(h.Inner.Harness, new ListMyCompetenciesTool(), User("ann")));
        var bob = await InvokeAsync(h.Inner.Harness, new ListMyCompetenciesTool(), User("bob"));

        // Assert
        var framework = Assert.Single(ann.GetProperty("frameworks").EnumerateArray());
        Assert.Equal("Safety", framework.GetProperty("name").GetString());
        Assert.Equal(3, Assert.Single(framework.GetProperty("competencies").EnumerateArray()).GetProperty("level").GetInt32());
        Assert.Equal("The learner holds no competency yet.", bob);
    }

    [Fact]
    public async Task EducationCreditTypeKind_ValidatesSaves_AndRefusesToDeleteATypeAPathRequires()
    {
        // Arrange
        await using var h = await CreateAsync();
        var kind = (AIRecordKind<EducationCreditType>)GetKinds(typeof(CertificationsToolsStartup))[CertificationsToolsStartup.CreditTypeKind];
        var used = await AddCreditTypeAsync(h, "CPD hours");
        var unused = await AddCreditTypeAsync(h, "CEU");
        await h.AddPathAsync(configure: path => path.InitialRequirements.Add(new CertificationRequirement { Kind = CertificationsConstants.RequirementKinds.CreditsEarned, TargetId = used.ItemId, MinimumGrade = 5 }));

        // Act
        var duplicate = await h.RunAsync(async services => await kind.ValidateAsync(services, new EducationCreditType { Name = "cpd HOURS" }, CancellationToken.None));
        var created = await h.RunAsync(async services =>
        {
            var type = new EducationCreditType { Name = " PDU ", Unit = "units" };
            await kind.SaveAsync(services, type, true, CancellationToken.None);
            return type;
        });
        var inUse = await h.RunAsync(async services => await kind.InUseAsync(services, used, CancellationToken.None));
        var free = await h.RunAsync(async services => await kind.InUseAsync(services, unused, CancellationToken.None));
        var deleted = await h.RunAsync(async services => await kind.DeleteAsync(services, unused, CancellationToken.None));
        var types = await h.RunAsync(services => services.GetRequiredService<IEducationCreditService>().ListTypesAsync());

        // Assert
        Assert.False(duplicate.Succeeded);
        Assert.Equal("PDU", created.Name);
        Assert.Contains("Workplace Safety", inUse, StringComparison.Ordinal);
        Assert.Null(free);
        Assert.True(deleted);
        Assert.Equal(new[] { "CPD hours", "PDU" }, types.Select(type => type.Name).Order(StringComparer.Ordinal));
        Assert.Equal("PDU", System.Text.Json.JsonSerializer.SerializeToElement(kind.Projection(created)).GetProperty("name").GetString());
    }

    [Theory]
    [MemberData(nameof(AllTools))]
    public void Tool_IsRegisteredWithItsTextsAndApproval(string toolName, bool requiresApproval)
    {
        // Act
        var tools = GetTools(typeof(CertificationsToolsStartup));

        // Assert
        Assert.True(tools.TryGetValue(toolName, out var tool), $"The tool '{toolName}' is not registered.");
        Assert.False(string.IsNullOrWhiteSpace(tool.Title));
        Assert.False(string.IsNullOrWhiteSpace(tool.Description));
        Assert.Equal("Learning", tool.Category);
        Assert.True(tool.IsSelectable());
        Assert.Equal(requiresApproval, tool.RequiresApproval);
        Assert.Equal(toolName, Tools.Single(candidate => candidate.Name == toolName).Create().Name);
    }

    [Fact]
    public void Startups_AreOnTheirFeatures_AndTheAgentCarriesNineteenTools()
    {
        // Act
        var tools = GetFeatures(typeof(CertificationsToolsStartup));
        var competencies = GetFeatures(typeof(CompetenciesToolsStartup));
        var agentStartup = GetFeatures(typeof(CertificationsAgentStartup));
        var agent = GetAgents(typeof(CertificationsAgentStartup))[CertificationsAgentStartup.AgentName];
        var kind = GetKinds(typeof(CertificationsToolsStartup))[CertificationsToolsStartup.CreditTypeKind];

        // Assert
        Assert.Equal(CertificationsConstants.Features.Certifications, tools.Feature);
        Assert.Equal(CertificationsConstants.Features.Competencies, competencies.Feature);
        Assert.Equal(CertificationsConstants.Features.Certifications, agentStartup.Feature);
        Assert.All(new[] { tools, competencies, agentStartup }, startup => Assert.Contains(AIFeatureIds.Agent, startup.Required));
        Assert.Equal(12, GetTools(typeof(CertificationsToolsStartup)).Count);
        Assert.Equal(ListMyCompetenciesTool.TheName, Assert.Single(GetTools(typeof(CompetenciesToolsStartup)).Keys));
        Assert.Equal(20, agent.ToolNames.Count);
        Assert.Contains("listEnrollments", agent.ToolNames);
        Assert.Equal("Learning Credentials Agent", agent.DisplayText);
        Assert.Contains("educationCreditType", agent.Instructions, StringComparison.Ordinal);
        Assert.All(Tools.Take(9), tool => Assert.Contains(tool.Name, agent.ToolNames));
        Assert.Contains("verifyCredential", agent.ToolNames);
        Assert.True(kind.CanWrite);
        Assert.Equal(LearningCertificationsPermissions.ManageEducationCredits.Name, kind.Permission.Name);
    }

    internal static async Task<CertificationHarness> CreateAsync(Action<IServiceCollection> configure = null)
    {
        var h = await CertificationHarness.CreateAsync(configure: services =>
        {
            var people = AddToolServices(services);
            people.Set("ann", "Ann Lee", "ann@contoso.com");
            people.Set("bob", "Bob Ray", "bob@contoso.com");
            services.RemoveAll<IContentDefinitionManager>();
            services.AddSingleton(Mock.Of<IContentDefinitionManager>());
            services.AddScoped<CertificationPathEditor>();
            services.AddScoped<LearnerCertificationPages>();
            services.AddScoped<EnrollmentReviewCertifications>();
            services.AddScoped<CertificationsText>();
            configure?.Invoke(services);
        });

        // The requirement targets are read from the content item index, as on the certification editor.
        await using (var session = h.Inner.Harness.Store.CreateSession())
        {
            var transaction = await session.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await new SchemaBuilder(h.Inner.Harness.Store.Configuration, transaction).CreateMapIndexTableAsync<ContentItemIndex>(table => table
                .Column<string>("ContentItemId", column => column.WithLength(26))
                .Column<string>("ContentItemVersionId", column => column.WithLength(26))
                .Column<bool>("Latest")
                .Column<bool>("Published")
                .Column<string>("ContentType", column => column.WithLength(255))
                .Column<DateTime>("ModifiedUtc", column => column.Nullable())
                .Column<DateTime>("PublishedUtc", column => column.Nullable())
                .Column<DateTime>("CreatedUtc", column => column.Nullable())
                .Column<string>("Owner", column => column.Nullable().WithLength(255))
                .Column<string>("Author", column => column.Nullable().WithLength(255))
                .Column<string>("DisplayText", column => column.Nullable().WithLength(255)));
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        h.Inner.Harness.Store.RegisterIndexes([new ContentItemIndexProvider()]);
        await h.RunAsync(async services =>
        {
            var session = services.GetRequiredService<ISession>();
            await session.SaveAsync(new ContentItem { ContentItemId = "safety", ContentItemVersionId = "safety-v1", ContentType = LearningConstants.ContentTypes.Course, DisplayText = "Safety course", Latest = true, Published = true });
            await session.SaveAsync(new ContentItem { ContentItemId = "final", ContentItemVersionId = "final-v1", ContentType = AssessmentsConstants.ContentTypes.Quiz, DisplayText = "Final exam", Latest = true, Published = true });
        });

        return h;
    }

    private static Task<EducationCreditType> AddCreditTypeAsync(CertificationHarness h, string name)
        => h.RunAsync(async services =>
        {
            var type = new EducationCreditType { Name = name, Unit = "hours" };
            Assert.Empty(await services.GetRequiredService<IEducationCreditService>().SaveTypeAsync(type));
            return type;
        });

    private static Task FlagAsync(CertificationHarness h, string enrollmentId)
        => h.RunAsync(async services =>
        {
            var store = services.GetRequiredService<EnrollmentStore>();
            var enrollment = await store.FindByIdAsync(enrollmentId);
            enrollment.Review = new EnrollmentReview { Reason = "ScoreChanged", FlaggedUtc = LearningTestHarness.Now };
            await store.SaveAsync(enrollment);
        });

    private static System.Text.Json.JsonElement JsonRequirements(string json)
        => System.Text.Json.JsonElement.Parse(json);
}
