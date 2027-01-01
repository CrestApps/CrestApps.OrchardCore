using System.Net;
using System.Text;
using CrestApps.OrchardCore.Learning.Business;
using CrestApps.OrchardCore.Learning.Models;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Data.Migration;
using OrchardCore.Data.Migration.Records;
using OrchardCore.Environment.Shell;
using OrchardCore.Lists.Models;
using OrchardCore.Media;
using OrchardCore.Title.Models;
using YesSql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// A new site set up from the Training business recipe, as its owner, a learner, an instructor and a visitor find it.
/// </summary>
public sealed class TrainingBusinessSetupTests : IClassFixture<TrainingBusinessSetupTests.TrainingSite>
{
    private readonly TrainingSite _site;

    public TrainingBusinessSetupTests(TrainingSite site)
    {
        _site = site;
    }

    [Fact]
    public async Task EveryMigrationOfTheSite_RanDuringSetup()
    {
        // Act: the site has not been restarted since its setup.
        var (registered, recorded) = await _site.InTenantAsync(ReadMigrationsAsync);

        // Assert
        Assert.NotEmpty(registered);
        Assert.Empty(registered.Except(recorded, StringComparer.Ordinal));
    }

    [Fact]
    public async Task AVisitor_SeesTheHomePageWithTheCourses_AndNoLearnerMenu()
    {
        // Arrange
        using var visitor = await _site.CreateClientAsync();

        // Act
        var home = await GetAsync(visitor, "");
        var catalog = await GetAsync(visitor, "learning/catalog");

        // Assert
        Assert.Equal(HttpStatusCode.OK, home.Status);
        Assert.Contains("Our courses", home.Html);
        Assert.Contains(TrainingSite.CourseTitle, home.Html);
        Assert.Contains("learning/catalog", home.Html);
        Assert.DoesNotContain("My learning", home.Html);
        Assert.Equal(HttpStatusCode.OK, catalog.Status);
        Assert.Contains(TrainingSite.CourseTitle, catalog.Html);
    }

    [Theory]
    [InlineData(TrainingSite.Learner, false)]
    [InlineData(TrainingSite.Instructor, true)]
    [InlineData(TestSiteLogin.UserName, true)]
    public async Task EachPerson_SeesTheirOwnMenus(string userName, bool opensAdmin)
    {
        // Arrange
        using var client = await _site.CreateClientAsync(userName);

        // Act
        var home = await GetAsync(client, "");
        var learning = await GetAsync(client, "learning");
        var admin = await GetAsync(client, "Admin");
        var guide = await GetAsync(client, "Admin/commerce/setup");

        // Assert
        Assert.Contains("My learning", home.Html);
        Assert.Equal(HttpStatusCode.OK, learning.Status);
        Assert.Equal(opensAdmin, admin.Status == HttpStatusCode.OK);
        Assert.Equal(userName == TestSiteLogin.UserName, guide.Status == HttpStatusCode.OK);

        if (userName == TrainingSite.Instructor)
        {
            Assert.Contains("learningCourses", admin.Html);
            Assert.DoesNotContain("commerce/setup", admin.Html);
        }
    }

    [Theory]
    [InlineData("privacy")]
    [InlineData("terms")]
    public async Task TheLegalPages_AreDraftsNobodyElseCanOpen(string path)
    {
        // Arrange
        using var visitor = await _site.CreateClientAsync();

        // Act
        var page = await GetAsync(visitor, path);
        var drafts = await _site.InTenantAsync(services => services.GetRequiredService<ISession>()
            .Query<ContentItem, ContentItemIndex>(index => index.ContentType == "Page" && index.Latest && !index.Published)
            .CountAsync(TestContext.Current.CancellationToken));

        // Assert
        Assert.Equal(HttpStatusCode.NotFound, page.Status);
        Assert.Equal(2, drafts);
    }

    [Fact]
    public async Task ALessonFile_IsOpenToNobodyWhoIsNotEnrolled()
    {
        // Arrange
        using var visitor = await _site.CreateClientAsync();
        using var learner = await _site.CreateClientAsync(TrainingSite.Learner);

        // Act
        var forVisitor = await GetAsync(visitor, _site.LessonFilePath);
        var forLearner = await GetAsync(learner, _site.LessonFilePath);
        var logo = await GetAsync(visitor, "media/logo.txt");

        // Assert: the media library's root is public, so a logo shows; a lesson's files are not.
        Assert.Equal(HttpStatusCode.NotFound, forVisitor.Status);
        Assert.Equal(HttpStatusCode.NotFound, forLearner.Status);
        Assert.Equal(HttpStatusCode.OK, logo.Status);
    }

    [Fact]
    public async Task TheSite_HasACertificateTemplate_AndTheLearningRoles()
    {
        // Act
        var (templates, roles) = await _site.InTenantAsync(async services => (
            await services.GetRequiredService<ISession>().Query<ContentItem, ContentItemIndex>(index => index.ContentType == SkillsConstants.CertificateTemplateContentType && index.Published).CountAsync(TestContext.Current.CancellationToken),
            (await services.GetRequiredService<global::OrchardCore.Security.Services.IRoleService>().GetRolesAsync()).Select(role => role.RoleName).ToArray()));

        // Assert
        Assert.Equal(1, templates);
        Assert.Contains("Course Author", roles);
        Assert.Contains("Instructor", roles);
        Assert.Contains("Learner", roles);
    }

    internal static async Task<(HashSet<string> Registered, HashSet<string> Recorded)> ReadMigrationsAsync(IServiceProvider services)
    {
        var record = await services.GetRequiredService<ISession>().Query<DataMigrationRecord>().FirstOrDefaultAsync(TestContext.Current.CancellationToken);

        return (
            services.GetServices<IDataMigration>().Select(migration => migration.GetType().FullName).ToHashSet(StringComparer.Ordinal),
            record.DataMigrations.Where(migration => migration.Version > 0).Select(migration => migration.DataMigrationClass).ToHashSet(StringComparer.Ordinal));
    }

    internal static async Task<(HttpStatusCode Status, string Html)> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// The site, with a published course that has a lesson with a file.
    /// </summary>
    public sealed class TrainingSite : IAsyncLifetime
    {
        public const string CourseTitle = "First aid at work";

        public const string Learner = "lee";

        public const string Instructor = "ines";

        private OrchardTestHost _host;

        public string LessonFilePath { get; private set; }

        public async ValueTask InitializeAsync()
        {
            _host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
            {
                ApplicationAssembly = typeof(TrainingBusinessSetupTests).Assembly,
                Name = "training-business",
                SiteTimeZone = "America/Los_Angeles",
            });

            await _host.SetupTenantAsync(ShellSettings.DefaultShellName, LearningBusinessConstants.Recipes.TrainingBusiness);
            await InTenantAsync(async services =>
            {
                await OrchardTestHost.CreateUserAsync(services, Learner);
                await OrchardTestHost.CreateUserAsync(services, Instructor, "Instructor");

                return true;
            });
            LessonFilePath = await InTenantAsync(CreateCourseAsync);
        }

        public Task<T> InTenantAsync<T>(Func<IServiceProvider, Task<T>> operation)
            => _host.InTenantAsync(ShellSettings.DefaultShellName, operation);

        public Task<HttpClient> CreateClientAsync(string userName = null)
            => _host.CreateClientAsync(userName: userName, cancellationToken: TestContext.Current.CancellationToken);

        public async ValueTask DisposeAsync()
        {
            if (_host is not null)
            {
                await _host.DisposeAsync();
            }
        }

        private static async Task<string> CreateCourseAsync(IServiceProvider services)
        {
            var contentManager = services.GetRequiredService<IContentManager>();
            var course = await contentManager.NewAsync(LearningConstants.ContentTypes.Course);
            course.DisplayText = CourseTitle;
            course.Alter<TitlePart>(part => part.Title = CourseTitle);
            await contentManager.CreateAsync(course, VersionOptions.Draft);

            var lesson = await contentManager.NewAsync(LearningConstants.ContentTypes.FileLesson);
            lesson.DisplayText = "Bandages";
            lesson.Alter<TitlePart>(part => part.Title = "Bandages");
            lesson.Alter<ContainedPart>(part =>
            {
                part.ListContentItemId = course.ContentItemId;
                part.ListContentType = course.ContentType;
            });
            await contentManager.CreateAsync(lesson, VersionOptions.Published);

            course.Alter<CourseOutlinePart>(part => part.Sections =
            [
                new CourseSection { Id = "s1", Title = "Basics", Items = [new CourseOutlineItem { ContentItemId = lesson.ContentItemId }] },
            ]);
            await contentManager.UpdateAsync(course);
            await contentManager.PublishAsync(course);

            var path = $"mediafields/{lesson.ContentType}/{lesson.ContentItemId}/guide.txt";
            var media = services.GetRequiredService<IMediaFileStore>();

            foreach (var file in new[] { path, "logo.txt" })
            {
                using var stream = new MemoryStream(Encoding.UTF8.GetBytes("Content"));
                await media.CreateFileFromStreamAsync(file, stream, overwrite: true);
            }

            return "media/" + path;
        }
    }
}
