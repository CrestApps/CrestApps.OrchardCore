using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Numbering;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.AI;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Skills.AI;

/// <summary>
/// <c>getSubjectSkills</c> answers anyone with View skills, and without it only the caller (their user or a record linked
/// to it) and the people they manage, saying the same for anybody else whether they exist or not. <c>listCertificates</c>
/// shows and finds the verification code of a certificate the site issued; <c>verifyCertificateCode</c> answers what the
/// public verification page shows; <c>saveCertificationType</c> sets the Issued Certificates card's settings and refuses
/// a template that is not a published Certificate Template.
/// </summary>
public sealed class SkillScopeAndVerificationToolTests
{
    private const string LuisId = "u-luis";
    private const string AnaId = "u-ana";

    [Fact]
    public async Task GetSubjectSkills_RefusesACallerWhoIsNotSignedIn()
    {
        // Arrange
        var services = AgentToolTestContext.CreateServices(signedIn: false).BuildServiceProvider();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new GetSubjectSkillsTool(), services, []);

        // Assert
        Assert.Equal(SkillsAIToolBase.NotAllowedMessage, result);
    }

    [Fact]
    public async Task GetSubjectSkills_WithoutViewSkills_ReadsTheCallersOwnSkills_AndNobodyElses()
    {
        // Arrange
        await using var harness = await CreateAsync(callerId: LuisId, viewSkills: false);
        var welding = await harness.AddSkillAsync("Welding");
        await harness.RunAsync(services => services.GetRequiredService<ISkillAssignmentService>().AssignAsync(SkillSubject.User(LuisId), new SkillAssignmentInput { SkillId = welding.ItemId, Proficiency = 3 }, "test"));

        // Act
        var own = AgentToolTestContext.ReadJson(await InvokeAsync(harness, new GetSubjectSkillsTool(), []));
        var other = await InvokeAsync(harness, new GetSubjectSkillsTool(), new() { ["subjectKind"] = "User", ["subjectId"] = AnaId });
        var ghost = await InvokeAsync(harness, new GetSubjectSkillsTool(), new() { ["subjectKind"] = "User", ["subjectId"] = "ghost" });

        // Assert
        Assert.Equal(LuisId, own.GetProperty("subject").GetProperty("id").GetString());
        Assert.Equal("Welding", Assert.Single(own.GetProperty("skills").EnumerateArray()).GetProperty("skillName").GetString());
        Assert.Equal(GetSubjectSkillsTool.OnlyOwnMessage, other);
        Assert.Equal(GetSubjectSkillsTool.OnlyOwnMessage, ghost);
    }

    [Fact]
    public async Task GetSubjectSkills_WithoutViewSkills_ReadsThePeopleTheCallerManages()
    {
        // Arrange
        await using var harness = await CreateAsync(callerId: LuisId, viewSkills: false, staff: new FakeStaffProvider { Allowed = true });

        // Act
        var managed = AgentToolTestContext.ReadJson(await InvokeAsync(harness, new GetSubjectSkillsTool(), new() { ["subjectKind"] = "Staff", ["subjectId"] = "s-priya" }));

        // Assert
        Assert.Equal("Priya Shah", managed.GetProperty("subject").GetProperty("name").GetString());
    }

    [Theory]
    [InlineData(true, "Paper copy is in the office")]
    [InlineData(false, null)]
    public async Task GetSubjectSkills_ShowsTheNotesOnACertificate_OnlyWithViewSkills(bool viewSkills, string expected)
    {
        // Arrange
        await using var harness = await CreateAsync(callerId: LuisId, viewSkills);
        var cpr = await harness.AddCertificationAsync("CPR");
        await harness.RunAsync(async services =>
        {
            var saved = await services.GetRequiredService<ICertificationRecordService>().SaveAsync(new CertificationRecord
            {
                SubjectKind = SkillSubjectKind.User,
                SubjectId = LuisId,
                CertificationId = cpr.ItemId,
                IssuedOn = SkillsTestHarness.Today.AddDays(-1),
                Notes = "Paper copy is in the office",
            }, "manager");

            Assert.True(saved.Succeeded, string.Join(" ", saved.Errors));
        });

        // Act
        var own = AgentToolTestContext.ReadJson(await InvokeAsync(harness, new GetSubjectSkillsTool(), []));

        // Assert
        var certificate = Assert.Single(own.GetProperty("certificates").EnumerateArray());
        Assert.Equal("CPR", certificate.GetProperty("certificationName").GetString());
        Assert.Equal(expected, certificate.TryGetProperty("notes", out var notes) ? notes.GetString() : null);
    }

    [Fact]
    public async Task ListCertificates_ShowsAndFindsTheVerificationCodeOfAnIssuedCertificate()
    {
        // Arrange
        await using var harness = await CreateAsync(callerId: AnaId, viewSkills: true);
        var cpr = await harness.AddCertificationAsync("CPR", certification => certification.GenerateNumbers = true);
        var issued = await IssueAsync(harness, cpr.ItemId);
        var formatted = CertificateVerificationCodes.Format(issued.VerificationCode);

        // Act
        var all = AgentToolTestContext.ReadJson(await InvokeAsync(harness, new ListCertificatesTool(), []));
        var byCode = AgentToolTestContext.ReadJson(await InvokeAsync(harness, new ListCertificatesTool(), new() { ["verificationCode"] = formatted.ToLowerInvariant() }));
        var unknown = AgentToolTestContext.ReadJson(await InvokeAsync(harness, new ListCertificatesTool(), new() { ["verificationCode"] = "AAAA-AAAA-AAAA-AAAA" }));

        // Assert
        var item = Assert.Single(all.GetProperty("items").EnumerateArray());
        Assert.Equal(formatted, item.GetProperty("verificationCode").GetString());
        Assert.True(item.GetProperty("issuedBySite").GetBoolean());
        Assert.Equal(issued.ItemId, Assert.Single(byCode.GetProperty("items").EnumerateArray()).GetProperty("id").GetString());
        Assert.Equal(0, unknown.GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task VerifyCertificateCode_AnswersWhatThePublicPageShows_AndRevocation()
    {
        // Arrange
        await using var harness = await CreateAsync(callerId: AnaId, viewSkills: true);
        var cpr = await harness.AddCertificationAsync("CPR", certification => certification.Issuer = "Red Cross");
        var issued = await IssueAsync(harness, cpr.ItemId);
        var code = CertificateVerificationCodes.Format(issued.VerificationCode);

        // Act
        var valid = AgentToolTestContext.ReadJson(await InvokeAsync(harness, new VerifyCertificateCodeTool(), new() { ["code"] = code.Replace("-", " ", StringComparison.Ordinal) }));
        await harness.RunAsync(services => services.GetRequiredService<ICertificateIssuer>().RevokeAsync(issued.ItemId, "admin", "Issued by mistake"));
        var revoked = AgentToolTestContext.ReadJson(await InvokeAsync(harness, new VerifyCertificateCodeTool(), new() { ["code"] = code }));
        var missing = AgentToolTestContext.ReadJson(await InvokeAsync(harness, new VerifyCertificateCodeTool(), new() { ["code"] = "nope" }));

        // Assert
        Assert.True(valid.GetProperty("found").GetBoolean());
        Assert.True(valid.GetProperty("valid").GetBoolean());
        Assert.Equal("Ana Lima", valid.GetProperty("holderName").GetString());
        Assert.Equal("CPR", valid.GetProperty("certificationName").GetString());
        Assert.Equal("Red Cross", valid.GetProperty("issuer").GetString());
        Assert.Equal("Revoked", revoked.GetProperty("state").GetString());
        Assert.False(revoked.GetProperty("valid").GetBoolean());
        Assert.False(missing.GetProperty("found").GetBoolean());
    }

    [Fact]
    public async Task VerifyCertificateCode_RefusesACallerWithoutViewSkills()
    {
        // Arrange
        var services = AgentToolTestContext.CreateServices(authorize: (asked, _) => asked.Name != SkillsPermissions.ViewSkills.Name).BuildServiceProvider();

        // Act
        var result = await AgentToolTestContext.InvokeAsync(new VerifyCertificateCodeTool(), services, new() { ["code"] = "ABCD" });

        // Assert
        Assert.Equal(SkillsAIToolBase.NotAllowedMessage, result);
    }

    [Fact]
    public async Task SaveCertificationType_SetsTheIssuedCertificateSettings_AndRefusesATemplateThatIsNotOne()
    {
        // Arrange
        var template = new ContentItem { ContentItemId = "tpl-1", ContentType = SkillsConstants.CertificateTemplateContentType, Published = true };
        var page = new ContentItem { ContentItemId = "page-1", ContentType = "Page", Published = true };
        await using var harness = await CreateAsync(callerId: AnaId, viewSkills: true, contentItems: [template, page]);
        var cpr = await harness.AddCertificationAsync("CPR");

        // Act
        var saved = AgentToolTestContext.ReadJson(await InvokeAsync(harness, new SaveCertificationTypeTool(), new()
        {
            ["certificationId"] = cpr.ItemId,
            ["generateNumbers"] = true,
            ["numberPrefix"] = "CPR-",
            ["certificateTemplateId"] = "tpl-1",
        }));
        var wrong = await InvokeAsync(harness, new SaveCertificationTypeTool(), new() { ["certificationId"] = cpr.ItemId, ["certificateTemplateId"] = "page-1" });
        var stored = await harness.RunAsync(async services => await services.GetRequiredService<ICertificationManager>().FindByIdAsync(cpr.ItemId), commit: false);

        // Assert
        var type = saved.GetProperty("certificationType");
        Assert.True(type.GetProperty("generateNumbers").GetBoolean());
        Assert.Equal("CPR-", type.GetProperty("numberPrefix").GetString());
        Assert.StartsWith("Nothing was saved: there is no published certificate template with the id 'page-1'.", wrong, StringComparison.Ordinal);
        Assert.True(stored.GenerateNumbers);
        Assert.Equal("tpl-1", stored.CertificateTemplateId);
    }

    [Fact]
    public void IssuedCertificatesStartup_RegistersVerifyCertificateCode_ForItsFeature()
    {
        // Act
        var services = new ServiceCollection();
        new IssuedCertificatesAIToolsStartup(new PassThroughStringLocalizer<IssuedCertificatesAIToolsStartup>()).ConfigureServices(services);
        using var provider = services.BuildServiceProvider();
        var tools = provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
        var feature = typeof(IssuedCertificatesAIToolsStartup).GetCustomAttributes(typeof(FeatureAttribute), false).Cast<FeatureAttribute>().Single();
        var required = typeof(IssuedCertificatesAIToolsStartup).GetCustomAttributes(typeof(RequireFeaturesAttribute), false).Cast<RequireFeaturesAttribute>().Single();

        // Assert
        var tool = Assert.Single(tools);
        Assert.Equal(VerifyCertificateCodeTool.TheName, tool.Key);
        Assert.Equal("Verify Certificate Code", tool.Value.Title);
        Assert.False(tool.Value.RequiresApproval);
        Assert.True(tool.Value.IsSelectable());
        Assert.Equal(SkillsConstants.Features.IssuedCertificates, feature.FeatureName);
        Assert.Contains(AIFeatureIds.Agent, required.RequiredFeatureNames);
    }

    private static async Task<CertificationRecord> IssueAsync(SkillsTestHarness harness, string certificationId)
    {
        var result = await harness.RunAsync(services => services.GetRequiredService<ICertificateIssuer>().IssueAsync(new CertificateIssueRequest
        {
            CertificationId = certificationId,
            Subject = SkillSubject.User(AnaId),
            SubjectName = "Ana Lima",
            Source = "Learning.CertificationPath",
            SourceId = "path-1:ana:1",
            IssuedOn = SkillsTestHarness.Today.AddDays(-1),
            Actor = "Learning",
        }));

        Assert.True(result.Succeeded, string.Join(" ", result.Errors));

        return result.Record;
    }

    private static Task<string> InvokeAsync(SkillsTestHarness harness, AIFunction tool, Dictionary<string, object> arguments)
        => harness.RunAsync(services => AgentToolTestContext.InvokeAsync(tool, services, arguments));

    private static Task<SkillsTestHarness> CreateAsync(string callerId, bool viewSkills, FakeStaffProvider staff = null, IEnumerable<ContentItem> contentItems = null)
        => SkillsTestHarness.CreateAsync(services =>
        {
            services.AddNumberSequence();

            var httpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, callerId), new Claim(ClaimTypes.Name, callerId)], "Test")),
            };

            var httpContextAccessor = new Mock<IHttpContextAccessor>();
            httpContextAccessor.Setup(accessor => accessor.HttpContext).Returns(httpContext);
            services.AddSingleton(httpContextAccessor.Object);
            services.AddSingleton<IAuthorizationService>(new FakeAuthorizationService((permission, _) => viewSkills || permission.Name != SkillsPermissions.ViewSkills.Name));

            var localClock = new Mock<ILocalClock>();
            localClock.Setup(clock => clock.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).ReturnsAsync((DateTimeOffset value) => value);
            services.AddSingleton(localClock.Object);

            var luis = new User { UserId = LuisId, UserName = "luis", Email = "luis@example.com" };
            var ana = new User { UserId = AnaId, UserName = "ana", Email = "ana@example.com" };
            var userManager = new Mock<UserManager<IUser>>(Mock.Of<IUserStore<IUser>>(), null, null, null, null, null, null, null, null);
            userManager.Setup(manager => manager.FindByIdAsync(LuisId)).ReturnsAsync(luis);
            userManager.Setup(manager => manager.FindByIdAsync(AnaId)).ReturnsAsync(ana);
            userManager.Setup(manager => manager.GetUserIdAsync(luis)).ReturnsAsync(LuisId);
            userManager.Setup(manager => manager.GetUserIdAsync(ana)).ReturnsAsync(AnaId);
            services.AddSingleton(userManager.Object);

            var displayNames = new Mock<IDisplayNameProvider>();
            displayNames.Setup(provider => provider.GetAsync(luis, It.IsAny<CancellationToken>())).ReturnsAsync("Luis Ortega");
            displayNames.Setup(provider => provider.GetAsync(ana, It.IsAny<CancellationToken>())).ReturnsAsync("Ana Lima");
            services.AddSingleton(displayNames.Object);

            var userSearch = new Mock<IUserSearchService>();
            userSearch.Setup(search => search.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync((IEnumerable<string> ids, CancellationToken _) => [.. ids.Where(id => id is LuisId or AnaId).Select(id => new UserSearchResult { UserId = id, UserName = id, DisplayName = id == LuisId ? "Luis Ortega" : "Ana Lima" })]);
            services.AddSingleton(userSearch.Object);
            services.AddScoped<ISkillSubjectProvider, UserSkillSubjectProvider>();

            if (staff is not null)
            {
                services.AddSingleton<ISkillSubjectProvider>(staff);
            }

            var items = (contentItems ?? []).ToDictionary(item => item.ContentItemId, StringComparer.Ordinal);
            var contentManager = new Mock<IContentManager>();
            contentManager.Setup(manager => manager.GetAsync(It.IsAny<string>(), It.IsAny<VersionOptions>()))
                .ReturnsAsync((string id, VersionOptions _) => items.GetValueOrDefault(id));
            services.AddSingleton(contentManager.Object);
        });

    private sealed class FakeStaffProvider : ISkillSubjectProvider
    {
        public bool Allowed { get; set; }

        public string Kind => SkillSubjectKind.Staff;

        public Task<IReadOnlyDictionary<string, string>> GetNamesAsync(IEnumerable<string> ids, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyDictionary<string, string>>(ids.Where(id => id == "s-priya").ToDictionary(id => id, _ => "Priya Shah"));

        public Task<bool> CanManageAsync(ClaimsPrincipal user, string id, CancellationToken cancellationToken = default)
            => Task.FromResult(Allowed);
    }
}
