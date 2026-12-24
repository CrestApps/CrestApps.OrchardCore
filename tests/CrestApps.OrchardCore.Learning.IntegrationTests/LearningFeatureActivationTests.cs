using CrestApps.OrchardCore.Learning.Commerce;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.Data.Migration;
using OrchardCore.Data.Migration.Records;
using OrchardCore.Environment.Extensions;
using OrchardCore.Environment.Shell;
using YesSql;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// Turning on every Learning feature in one go on a new online store, as from the Features page, runs the migration of
/// every feature in that same activation, so Learning Commerce's tables are there without restarting the site. Orchard
/// Core stops running the migrations of a feature for the rest of an activation when one of them returns 0, so the
/// learning path products migration, which waits for the Learning Path type, used to stop Learning Commerce's own
/// migration whenever it happened to run first.
/// </summary>
public sealed class LearningFeatureActivationTests
{
    private static readonly string[] _learningFeatures =
    [
        "CrestApps.OrchardCore.Learning",
        "CrestApps.OrchardCore.Learning.AI",
        "CrestApps.OrchardCore.Learning.AI.Authoring",
        "CrestApps.OrchardCore.Learning.Assessments",
        "CrestApps.OrchardCore.Learning.Assessments.Gradebook",
        "CrestApps.OrchardCore.Learning.Certifications",
        "CrestApps.OrchardCore.Learning.Classes",
        "CrestApps.OrchardCore.Learning.Commerce",
        "CrestApps.OrchardCore.Learning.Coursework",
        "CrestApps.OrchardCore.Learning.Credentials",
        "CrestApps.OrchardCore.Learning.LearnerPages",
        "CrestApps.OrchardCore.Learning.Lti",
        "CrestApps.OrchardCore.Learning.Packages.Scorm",
        "CrestApps.OrchardCore.Learning.Programs",
        "CrestApps.OrchardCore.Learning.Programs.RequiredLearning",
        "CrestApps.OrchardCore.Learning.Programs.TeamLearning",
        "CrestApps.OrchardCore.Learning.SelfEnrollment",
        "CrestApps.OrchardCore.Learning.Xapi",
    ];

    [Fact]
    public async Task EnablingEveryLearningFeatureAtOnce_OnANewOnlineStore_RunsLearningCommercesMigration_WithoutARestart()
    {
        // Arrange
        await using var host = await StartAsync("OnlineStore");

        // Act: one bulk enable, as the Features page does.
        await host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var features = services.GetRequiredService<IShellFeaturesManager>();
            var available = await features.GetAvailableFeaturesAsync();

            await features.EnableFeaturesAsync(available.Where(feature => _learningFeatures.Contains(feature.Id)), force: true);

            return true;
        });

        // Assert: the next scope is the new shell, whose activation ran the migrations.
        var (versions, owners) = await host.InTenantAsync<(Dictionary<string, int?> Versions, string Owners)>(ShellSettings.DefaultShellName, async services =>
        {
            var record = await services.GetRequiredService<global::YesSql.ISession>().Query<DataMigrationRecord>().FirstOrDefaultAsync(TestContext.Current.CancellationToken);
            var migrations = services.GetServices<IDataMigration>().Where(migration => migration.GetType().Namespace == "CrestApps.OrchardCore.Learning.Commerce.Migrations").ToArray();
            var typeFeatures = services.GetRequiredService<ITypeFeatureProvider>();

            return (
                record.DataMigrations.Where(migration => migration.DataMigrationClass.StartsWith("CrestApps.OrchardCore.Learning.Commerce.", StringComparison.Ordinal)).ToDictionary(migration => migration.DataMigrationClass.Split('.')[^1], migration => migration.Version),
                string.Join("; ", migrations.Select(migration => migration.GetType().Name + " -> " + string.Join(", ", typeFeatures.GetFeaturesForDependency(migration.GetType()).Select(feature => feature.Id)))));
        });

        Assert.True(versions.TryGetValue("LearningCommerceMigrations", out var version) && version > 0, $"Learning Commerce's migration did not run. Recorded: {string.Join(", ", versions.Select(pair => pair.Key + "=" + pair.Value))}. Owners: {owners}");

        var pools = await host.InTenantAsync(ShellSettings.DefaultShellName, services => services.GetRequiredService<global::YesSql.ISession>().QueryIndex<global::CrestApps.OrchardCore.Learning.Commerce.Core.Indexes.LicensePoolIndex>(LearningCommerceConstants.CollectionName).CountAsync());
        Assert.Equal(0, pools);

        // Learning paths are sold on their pages in the same activation too, not after the next restart.
        Assert.Equal(1, versions.GetValueOrDefault("LearningPathProductMigrations"));
        var pathSold = await host.InTenantAsync(ShellSettings.DefaultShellName, async services => (await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync(global::CrestApps.OrchardCore.Learning.Programs.ProgramsConstants.LearningPathContentType))?.Parts.Any(part => part.Name == "LearningProductPart") == true);
        Assert.True(pathSold);
    }

    [Fact]
    public async Task EnablingLearningSurveys_AfterLearning_AddsTheSurveyItemTypesToTheCourseList()
    {
        // Arrange: a site that already has Learning, so the Course type exists.
        await using var host = await StartAsync(OrchardTestHost.BlankRecipe);
        await host.EnableFeaturesAsync(ShellSettings.DefaultShellName, "CrestApps.OrchardCore.Learning");

        // Act: Learning Surveys defines its item types in its own migration, then adds them to the course list.
        await host.EnableFeaturesAsync(ShellSettings.DefaultShellName, "CrestApps.OrchardCore.Learning.Surveys");

        // Assert: the new shell's Course list part may contain the new types, next to the ones Learning added.
        var contained = await host.InTenantAsync(ShellSettings.DefaultShellName, async services =>
        {
            var course = await services.GetRequiredService<IContentDefinitionManager>().GetTypeDefinitionAsync("Course");
            var list = course.Parts.Single(part => part.PartDefinition.Name == nameof(global::OrchardCore.Lists.Models.ListPart));

            return list.GetSettings<global::OrchardCore.Lists.Models.ListPartSettings>().ContainedContentTypes ?? [];
        });

        Assert.Contains("FeedbackSurvey", contained);
        Assert.Contains("Choice", contained);
        Assert.Contains("PageLesson", contained);
    }

    private static async Task<OrchardTestHost> StartAsync(string recipeName)
    {
        var host = await OrchardTestHost.StartAsync(new OrchardTestHostOptions
        {
            ApplicationAssembly = typeof(LearningFeatureActivationTests).Assembly,
            Name = "learning-activation",
            SiteTimeZone = "America/Los_Angeles",
        });

        try
        {
            await host.SetupTenantAsync(ShellSettings.DefaultShellName, recipeName);
        }
        catch
        {
            await host.DisposeAsync();

            throw;
        }

        return host;
    }
}
