using System.IO.Compression;
using System.Security.Claims;
using System.Text;
using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Learning.Business;
using CrestApps.OrchardCore.Learning.Certifications.Services;
using CrestApps.OrchardCore.Learning.Commerce.Models;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Learning.Packages;
using CrestApps.OrchardCore.Learning.Packages.Models;
using CrestApps.OrchardCore.Products.Core.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Testing;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Security;
using OrchardCore.Users;
using YesSql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The steps the training modules add to Commerce's setup guide: each says it is done from what the site has, and its
/// quick action does the whole step for a person who may.
/// </summary>
public sealed class TrainingSetupGuideTests : IClassFixture<TrainingSetupGuideTests.Host>
{
    private static readonly string[] _trainingSteps = ["brand", "first-course", "course-price", "course-certificate", "team-seats", "test-enrollment"];

    private readonly Host _host;

    public TrainingSetupGuideTests(Host host)
    {
        _host = host;
    }

    [Fact]
    public async Task AStoreWithoutLearning_HasNoTrainingSteps()
    {
        // Arrange
        var store = await _host.Site.CreateTenantAsync("OnlineStore");

        // Act
        var steps = await _host.Site.InTenantAsync(store.Name, services => Task.FromResult(services.GetServices<IStoreSetupStep>().Select(step => step.Name).ToArray()));

        // Assert
        Assert.NotEmpty(steps);
        Assert.Empty(steps.Intersect(_trainingSteps));
    }

    [Fact]
    public async Task TheStepsOfANewSite_AreDoneOneByOne_FromWhatTheSiteHas()
    {
        // Arrange
        var site = await _host.Site.CreateTenantAsync(LearningBusinessConstants.Recipes.TrainingBusiness);

        foreach (var name in _trainingSteps)
        {
            Assert.False((await DescribeAsync(site, name)).IsDone, name);
        }

        // Act: each quick action, as the owner.
        await RunAsync(site, "brand", new() { ["scheme"] = await ChoiceAsync(site, "brand", "scheme", "Ocean") });
        await RunAsync(site, "first-course", [], Package("Working at heights"));
        var course = await SingleAsync(site, LearningConstants.ContentTypes.Course);
        await RunAsync(site, "course-price", new() { ["course"] = course.ContentItemId, ["price"] = "49.5" });
        await RunAsync(site, "course-certificate", new() { ["course"] = course.ContentItemId, ["issuer"] = "Contoso Training", ["months"] = "24", ["packages"] = "count" });
        await RunAsync(site, "team-seats", new() { ["course"] = course.ContentItemId, ["seats"] = "10", ["price"] = "400" });
        await RunAsync(site, "test-enrollment", []);

        // Assert
        foreach (var name in _trainingSteps)
        {
            Assert.True((await DescribeAsync(site, name)).IsDone, name);
        }

        course = await SingleAsync(site, LearningConstants.ContentTypes.Course);
        var package = await SingleAsync(site, PackagesConstants.ContentTypes.Package);
        var pack = await SingleAsync(site, "CourseSeatPack");

        Assert.True(course.Published);
        Assert.Equal("Working at heights", course.DisplayText);
        Assert.Equal(49.5m, course.Get<ProductPart>(nameof(ProductPart)).Price);
        Assert.Equal("USD", course.Get<ProductPart>(nameof(ProductPart)).Currency);
        Assert.Equal(EnrollmentMode.Closed, course.Get<CoursePart>(nameof(CoursePart)).EnrollmentMode);

        var item = Assert.Single(Assert.Single(course.Get<CourseOutlinePart>(nameof(CourseOutlinePart)).Sections).Items);
        Assert.True(item.Required);
        Assert.Equal(package.ContentItemId, item.ContentItemId);
        Assert.Equal("SCORM 1.2", package.Get<LearningPackagePart>(nameof(LearningPackagePart)).Standard);

        // The package's own report completes it, not opening its page.
        var courseItem = package.Get<CourseItemPart>(nameof(CourseItemPart));
        Assert.Equal((PackagesConstants.PackageKind, CompletionModes.PackageReported), (courseItem.Kind, courseItem.CompletionMode));

        var grant = Assert.Single(pack.Get<LearningProductPart>(nameof(LearningProductPart)).Grants);
        Assert.Equal((LearningProductGrantKind.Seats, course.ContentItemId, 10), (grant.Kind, grant.TargetId, grant.Seats));

        var certification = await _host.Site.InTenantAsync(site.Name, async services =>
        {
            var path = Assert.Single(await services.GetRequiredService<ICertificationPathService>().ListByTargetAsync(course.ContentItemId));

            return await services.GetRequiredService<ICertificationManager>().FindByIdAsync(path.CertificationId);
        });
        Assert.Equal(("Working at heights", "Contoso Training", 24), (certification.Name, certification.Issuer, certification.ValidityMonths));
        Assert.True(certification.GenerateNumbers);
        Assert.NotNull(certification.CertificateTemplateId);
    }

    [Theory]
    [InlineData("count", true)]
    [InlineData("ignore", false)]
    [InlineData(null, false)]
    public async Task TheResultOfAPackage_CountsTowardTheCertificate_OnlyWhenTheOwnerChoosesIt(string choice, bool counts)
    {
        // Arrange
        var site = await _host.Site.CreateTenantAsync(LearningBusinessConstants.Recipes.TrainingBusiness);
        await RunAsync(site, "first-course", [], Package("Working at heights"));
        var course = await SingleAsync(site, LearningConstants.ContentTypes.Course);

        // Act
        var result = await RunAsync(site, "course-certificate", new() { ["course"] = course.ContentItemId, ["issuer"] = "Contoso Training", ["packages"] = choice });

        // Assert
        var package = await SingleAsync(site, PackagesConstants.ContentTypes.Package);
        Assert.True(package.Published);
        Assert.Equal(counts, package.Get<CourseItemPart>(nameof(CourseItemPart)).AllowSelfReported);
        Assert.Equal(!counts, result.Message.Value.Contains("unless", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ACourseStartedEmpty_StaysADraft_UntilTheOwnerPublishesIt()
    {
        // Arrange
        var site = await _host.Site.CreateTenantAsync(LearningBusinessConstants.Recipes.TrainingBusiness);

        // Act
        await RunAsync(site, "first-course", new() { ["title"] = "Ladder safety" });
        var started = await DescribeAsync(site, "first-course");
        var course = await SingleAsync(site, LearningConstants.ContentTypes.Course);
        using var owner = await _host.Site.CreateClientAsync(site.BaseAddress, TestSiteLogin.UserName, cancellationToken: TestContext.Current.CancellationToken);
        var guide = await owner.GetStringAsync("Admin/commerce/setup", TestContext.Current.CancellationToken);
        var priced = await RunAsync(site, "course-price", new() { ["course"] = course.ContentItemId, ["price"] = "20" });
        var pricedDraft = await SingleAsync(site, LearningConstants.ContentTypes.Course);

        // Assert
        Assert.False(started.IsDone);
        Assert.Contains($"ContentItems/{course.ContentItemId}/Edit", guide);
        Assert.False(pricedDraft.Published);
        Assert.Equal(20m, pricedDraft.Get<ProductPart>(nameof(ProductPart)).Price);
        Assert.Contains("once you publish it", priced.Message.Value);
        Assert.Empty((await DescribeAsync(site, "test-enrollment")).Fields);
        Assert.Null((await DescribeAsync(site, "test-enrollment")).ActionText);
    }

    [Fact]
    public async Task WhatIsWrong_IsRefusedWithAReason_AndChangesNothing()
    {
        // Arrange
        var site = await _host.Site.CreateTenantAsync(LearningBusinessConstants.Recipes.TrainingBusiness);

        // Act and assert
        await RefuseAsync(site, "brand", []);
        await RefuseAsync(site, "brand", [], new StoreSetupFile("logo.png", 6, () => new MemoryStream("<html>"u8.ToArray())), "logo");
        await RefuseAsync(site, "first-course", []);
        await RefuseAsync(site, "first-course", [], new StoreSetupFile("notes.txt", 5, () => new MemoryStream("notes"u8.ToArray())));
        await RefuseAsync(site, "first-course", new() { ["title"] = new string('a', 300) });
        Assert.Equal(0, await CountAsync(site, LearningConstants.ContentTypes.Course));
        Assert.Equal(0, await CountAsync(site, PackagesConstants.ContentTypes.Package));

        await RunAsync(site, "first-course", [], Package("Forklifts"));
        var course = await SingleAsync(site, LearningConstants.ContentTypes.Course);
        var home = await SingleAsync(site, "HomePage");

        foreach (var price in new[] { null, "0", "-5", "1e3", "ten" })
        {
            await RefuseAsync(site, "course-price", new() { ["course"] = course.ContentItemId, ["price"] = price });
        }

        await RefuseAsync(site, "course-price", new() { ["course"] = home.ContentItemId, ["price"] = "5" });
        await RefuseAsync(site, "course-certificate", new() { ["course"] = home.ContentItemId, ["issuer"] = "Contoso" });
        await RefuseAsync(site, "course-certificate", new() { ["course"] = course.ContentItemId, ["months"] = "0" });
        await RefuseAsync(site, "team-seats", new() { ["course"] = course.ContentItemId, ["seats"] = "0", ["price"] = "5" });
        await RefuseAsync(site, "test-enrollment", new() { ["course"] = home.ContentItemId });
        Assert.Null((await SingleAsync(site, LearningConstants.ContentTypes.Course)).Get<ProductPart>(nameof(ProductPart))?.Price);
    }

    [Fact]
    public async Task SettingUpTheStore_IsNotEnoughToChangeWhatOtherPermissionsProtect()
    {
        // Arrange: someone who may open the guide, and nothing else.
        var site = await _host.Site.CreateTenantAsync(LearningBusinessConstants.Recipes.TrainingBusiness);
        await RunAsync(site, "first-course", [], Package("Forklifts"));
        var course = await SingleAsync(site, LearningConstants.ContentTypes.Course);
        await _host.Site.InTenantAsync(site.Name, async services =>
        {
            var role = new Role { RoleName = "Store helper" };
            role.RoleClaims.Add(RoleClaim.Create(CommercePermissions.SetUpStore.Name));
            role.RoleClaims.Add(RoleClaim.Create("AccessAdminPanel"));
            await services.GetRequiredService<RoleManager<IRole>>().CreateAsync(role);
            await OrchardTestHost.CreateUserAsync(services, "sam", "Store helper");
        });

        // Act and assert
        await RefuseAsync(site, "brand", new() { ["scheme"] = await ChoiceAsync(site, "brand", "scheme", "Ocean") }, userName: "sam");
        await RefuseAsync(site, "first-course", new() { ["title"] = "Mine" }, userName: "sam");
        await RefuseAsync(site, "course-price", new() { ["course"] = course.ContentItemId, ["price"] = "1" }, userName: "sam");
        await RefuseAsync(site, "course-certificate", new() { ["course"] = course.ContentItemId, ["issuer"] = "Sam" }, userName: "sam");
        await RefuseAsync(site, "team-seats", new() { ["course"] = course.ContentItemId, ["seats"] = "1", ["price"] = "1" }, userName: "sam");
        await RefuseAsync(site, "test-enrollment", [], userName: "sam");
    }

    private Task<StoreSetupStepDescription> DescribeAsync(TestTenant site, string name)
        => _host.Site.InTenantAsync(site.Name, services => Step(services, name).DescribeAsync(TestContext.Current.CancellationToken));

    private async Task<string> ChoiceAsync(TestTenant site, string name, string field, string text)
        => (await DescribeAsync(site, name)).Fields.Single(entry => entry.Name == field).Options.Single(option => option.Value == text).Key;

    private async Task<StoreSetupActionResult> RunAsync(TestTenant site, string name, Dictionary<string, string> values, StoreSetupFile file = null)
    {
        var result = await TryAsync(site, name, values, file, "file", TestSiteLogin.UserName);

        Assert.True(result.Succeeded, $"{name}: {result.Message?.Value}");

        return result;
    }

    private async Task RefuseAsync(TestTenant site, string name, Dictionary<string, string> values, StoreSetupFile file = null, string field = "file", string userName = TestSiteLogin.UserName)
    {
        var result = await TryAsync(site, name, values, file, field, userName);

        Assert.False(result.Succeeded, $"{name} accepted {string.Join(", ", values)}.");
        Assert.False(string.IsNullOrWhiteSpace(result.Message?.Value), name);
    }

    private Task<StoreSetupActionResult> TryAsync(TestTenant site, string name, Dictionary<string, string> values, StoreSetupFile file, string field, string userName)
        => _host.Site.InTenantAsync(site.Name, async services => await Step(services, name).RunAsync(new StoreSetupActionContext
        {
            Values = values,
            Files = file is null ? [] : new Dictionary<string, StoreSetupFile> { [field] = file },
            User = await PrincipalAsync(services, userName),
        }, TestContext.Current.CancellationToken));

    private static IStoreSetupStep Step(IServiceProvider services, string name)
        => services.GetServices<IStoreSetupStep>().Single(step => step.Name == name);

    private static async Task<ClaimsPrincipal> PrincipalAsync(IServiceProvider services, string userName)
        => await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName));

    private async Task<ContentItem> SingleAsync(TestTenant site, string contentType)
        => Assert.Single(await _host.Site.InTenantAsync(site.Name, async services => (await services.GetRequiredService<ISession>()
            .Query<ContentItem, ContentItemIndex>(index => index.ContentType == contentType && index.Latest)
            .ListAsync(TestContext.Current.CancellationToken)).ToArray()));

    private Task<int> CountAsync(TestTenant site, string contentType)
        => _host.Site.InTenantAsync(site.Name, services => services.GetRequiredService<ISession>()
            .QueryIndex<ContentItemIndex>(index => index.ContentType == contentType)
            .CountAsync(TestContext.Current.CancellationToken));

    private static StoreSetupFile Package(string title)
    {
        using var stream = new MemoryStream();

        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(archive, "imsmanifest.xml", $"""
                <?xml version="1.0" encoding="UTF-8"?>
                <manifest identifier="setup.guide" version="1" xmlns="http://www.imsproject.org/xsd/imscp_rootv1p1p2" xmlns:adlcp="http://www.adlnet.org/xsd/adlcp_rootv1p2">
                  <metadata><schema>ADL SCORM</schema><schemaversion>1.2</schemaversion></metadata>
                  <organizations default="O"><organization identifier="O"><title>{title}</title><item identifier="I1" identifierref="R1"><title>{title}</title></item></organization></organizations>
                  <resources><resource identifier="R1" type="webcontent" adlcp:scormtype="sco" href="index.html"><file href="index.html"/></resource></resources>
                </manifest>
                """);
            Add(archive, "index.html", "<!DOCTYPE html><html><head><title>Lesson</title></head><body>Lesson</body></html>");
        }

        var content = stream.ToArray();

        return new StoreSetupFile("course.zip", content.Length, () => new MemoryStream(content));
    }

    private static void Add(ZipArchive archive, string name, string content)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    /// <summary>
    /// The host the tests' sites run on.
    /// </summary>
    public sealed class Host : IAsyncLifetime
    {
        public OrchardTestHost Site { get; private set; }

        public async ValueTask InitializeAsync()
        {
            Site = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
            {
                ApplicationAssembly = typeof(TrainingSetupGuideTests).Assembly,
                Name = "training-guide",
                RunBackgroundTasks = false,
            });
        }

        public async ValueTask DisposeAsync()
        {
            if (Site is not null)
            {
                await Site.DisposeAsync();
            }
        }
    }
}
