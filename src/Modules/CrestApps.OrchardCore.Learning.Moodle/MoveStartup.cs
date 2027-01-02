using CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Certificates;
using CrestApps.OrchardCore.Learning.Moodle.Drivers;
using CrestApps.OrchardCore.Learning.Moodle.Invitations;
using CrestApps.OrchardCore.Learning.Moodle.Migrations;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Certificates;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Coursework;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Learners;
using CrestApps.OrchardCore.Learning.Moodle.Moves.People;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Roles;
using CrestApps.OrchardCore.Learning.Moodle.Services;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using CrestApps.OrchardCore.PersonalData.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.ResourceManagement;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Learning.Moodle;

/// <summary>
/// Registers the move of a whole Moodle site.
/// </summary>
[Feature(MoodleConstants.MoveFeature)]
public sealed class MoveStartup : StartupBase
{
    private readonly IShellConfiguration _configuration;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoveStartup"/> class.
    /// </summary>
    /// <param name="configuration">The tenant configuration.</param>
    public MoveStartup(IShellConfiguration configuration)
    {
        _configuration = configuration;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<MoodleMoveOptions>(_configuration.GetSection(MoodleConstants.MoveConfigurationSection));
        services.AddSingleton(serviceProvider => serviceProvider.GetRequiredService<IOptions<MoodleImportOptions>>().Value.ToLimits());
        services.AddMoodleMove();
        services.AddDataMigration<MoodleMoveMigrations>();
        services.AddPermissionProvider<MoodlePermissionProvider>();
        services.AddSingleton<IBackgroundTask, MoodleMoveBackgroundTask>();
        services.AddSingleton<IBackgroundTask, MoodleSourceCleanupBackgroundTask>();
        services.AddScoped<MoodleMovePages>();
        services.AddScoped<MoodlePackagePages>();
        services.AddScoped<MoodleReportPages>();
        services.AddScoped<MoodleComparisonPages>();
        services.AddPersonalDataContributor<MoodlePersonalDataContributor>();
        services.AddNavigationProvider<MoodleAdminMenu>();
        services.AddDisplayDriver<MoodleSource, MoodleSourceDisplayDriver>();
        services.AddDisplayDriver<MoodlePackageRow, MoodlePackageRowDisplayDriver>();
        services.AddDisplayDriver<MoodleFileRow, MoodleFileRowDisplayDriver>();
        services.AddDisplayDriver<MoodleRunRow, MoodleRunRowDisplayDriver>();
        services.AddDisplayDriver<MoodleRecordRow, MoodleRecordRowDisplayDriver>();
        services.AddDisplayDriver<MoodleQuestionnaire, MoodleQuestionnaireDisplayDriver>();
        services.AddDisplayDriver<MoodleDifferenceRow, MoodleDifferenceRowDisplayDriver>();
        services.AddDisplayDriver<MoodleAcceptanceForm, MoodleAcceptanceFormDisplayDriver>();
        services.AddDisplayDriver<MoodleSignOffForm, MoodleSignOffFormDisplayDriver>();

        services.AddMoodlePeople();
        services.AddMoodleCourses();
        services.AddMoodleRoles();
        services.AddMoodleLearners();
        services.AddMoodleAttempts();
        services.AddMoodleCoursework();
        services.AddMoodleGrades();
        services.AddMoodleCertificates();
        services.AddMoodleRecordCarrier<MoodleBadgeCredentialCarrier>();
        services.AddMoodleCompetencies();
        services.AddMoodleArchiveMove();
        services.AddMoodleUnmovedRecords();
        services.AddMoodleComparisons();
        services.AddMoodleInvitations();
    }
}
