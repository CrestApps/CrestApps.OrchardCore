using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Moodle;

/// <summary>
/// Registers the Moodle course backup import.
/// </summary>
[Feature(MoodleConstants.ImportFeature)]
public sealed class Startup : StartupBase
{
    private readonly IShellConfiguration _configuration;

    /// <summary>
    /// Initializes a new instance of the <see cref="Startup"/> class.
    /// </summary>
    /// <param name="configuration">The tenant configuration.</param>
    public Startup(IShellConfiguration configuration)
    {
        _configuration = configuration;
    }

    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<MoodleImportOptions>(_configuration.GetSection("CrestApps:Learning:MoodleImport"));
        services.AddSingleton<MoodleWorkspaces>();
        services.AddSingleton<IContentTransferFileFormatProvider, MoodleFileFormatProvider>();
        services.AddScoped<IContentImportHandler, MoodleImportHandler>();
        services.AddScoped<MoodleCohortLinks>();
        services.AddScoped<MoodleQuestionBanks>();
        services.AddScoped<IContentImportRowFilter, MoodleSourceRowFilter>();
        services.AddScoped<IContentImportRowTypeProvider, MoodleRowTypeProvider>();
    }
}
