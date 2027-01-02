using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using CrestApps.OrchardCore.Learning.Moodle.Drivers;
using CrestApps.OrchardCore.Learning.Moodle.Migrations;
using CrestApps.OrchardCore.Learning.Moodle.Services;
using CrestApps.OrchardCore.Learning.Moodle.ViewModels;
using CrestApps.OrchardCore.PersonalData.Core;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Learning.Moodle;

/// <summary>
/// Registers what was kept of Moodle courses to be read.
/// </summary>
[Feature(MoodleConstants.ArchiveFeature)]
public sealed class ArchiveStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddMoodleArchive();
        services.AddDataMigration<MoodleArchiveMigrations>();
        services.AddScoped<MoodleArchivePages>();
        services.AddPersonalDataContributor<MoodleArchivePersonalDataContributor>();
        services.AddNavigationProvider<MoodleArchiveAdminMenu>();
        services.AddResourceConfiguration<MoodleResourceConfiguration>();
        services.AddDisplayDriver<MoodleArchiveRow, MoodleArchiveRowDisplayDriver>();
    }
}
