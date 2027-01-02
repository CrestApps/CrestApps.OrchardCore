using CrestApps.OrchardCore.BackgroundWork;
using CrestApps.OrchardCore.ContentTransfer.BackgroundTasks;
using CrestApps.OrchardCore.ContentTransfer.Drivers;
using CrestApps.OrchardCore.ContentTransfer.FileFormats;
using CrestApps.OrchardCore.ContentTransfer.Handlers;
using CrestApps.OrchardCore.ContentTransfer.Handlers.Fields;
using CrestApps.OrchardCore.ContentTransfer.Indexes;
using CrestApps.OrchardCore.ContentTransfer.Jobs;
using CrestApps.OrchardCore.ContentTransfer.Migrations;
using CrestApps.OrchardCore.ContentTransfer.Models;
using CrestApps.OrchardCore.ContentTransfer.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Alias.Models;
using OrchardCore.ArchiveLater.Models;
using OrchardCore.Autoroute.Models;
using OrchardCore.BackgroundTasks;
using OrchardCore.ContentFields.Fields;
using OrchardCore.ContentTypes.Editors;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.FileStorage.FileSystem;
using OrchardCore.Html.Models;
using OrchardCore.Liquid.Models;
using OrchardCore.Markdown.Fields;
using OrchardCore.Markdown.Models;
using OrchardCore.Media.Fields;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.PublishLater.Models;
using OrchardCore.ResourceManagement;
using OrchardCore.Security.Permissions;
using OrchardCore.Taxonomies.Fields;
using OrchardCore.Title.Models;
using YesSql.Filters.Query;

namespace CrestApps.OrchardCore.ContentTransfer;

public sealed class Startup : StartupBase
{
    private readonly IShellConfiguration _configuration;

    public Startup(IShellConfiguration configuration)
    {
        _configuration = configuration;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTransient<IConfigureOptions<ResourceManagementOptions>, ResourceManagementOptionsConfiguration>();
        services.AddSingleton<IContentTransferChunkFileUploadService, ContentTransferChunkFileUploadService>();

        services.AddSingleton<IContentTransferFileStore>(serviceProvider =>
        {
            var shellOptions = serviceProvider.GetRequiredService<IOptions<ShellOptions>>().Value;
            var shellSettings = serviceProvider.GetRequiredService<ShellSettings>();
            var logger = serviceProvider.GetRequiredService<ILogger<FileSystemStore>>();
            var path = Path.Combine(shellOptions.ShellsApplicationDataPath, shellOptions.ShellsContainerName, shellSettings.Name, "Temp");
            var fileStore = new FileSystemStore(path, logger);

            return new ContentTransferFileStore(fileStore);
        });

        services.AddSingleton<IContentTransferFileFormatProvider, CsvContentTransferFileFormatProvider>();

        services.AddDataMigration<ContentTransferMigrations>();
        services.AddIndexProvider<ContentTransferEntryIndexProvider>();
        services.AddScoped<IAuthorizationHandler, ContentTypeAuthorizationHandler>();
        services.AddScoped<IPermissionProvider, PermissionsProvider>();
        services.AddScoped<IDisplayDriver<ImportContent>, ImportContentDisplayDriver>();

        services.AddScoped<IContentImportHandlerResolver, ContentImportHandlerResolver>();
        services.AddScoped<IContentImportManager, ContentImportManager>();
        services.AddScoped<IContentTransferImportTargetResolver, DefaultContentTransferImportTargetResolver>();
        services.AddScoped<IContentTransferEntryManager, ContentTransferEntryManager>();
        services.AddScoped<IContentTypeDefinitionDisplayDriver, ContentTypeTransferSettingsDisplayDriver>();
        services.AddScoped<IContentImportHandler, CommonContentImportHandler>();
        services.AddScoped<INavigationProvider, AdminMenu>();
        services.Configure<ContentImportOptions>(_configuration.GetSection("CrestApps:ContentTransfer"));
        services.Configure<BackgroundWorkPacingOptions>(_configuration.GetSection(BackgroundWorkPacingOptions.SectionName));
        services.AddJob<ImportFilesJob>(ImportFilesJob.Name, ImportFilesJob.Describe)
            .ReplaceBackgroundTask(ImportFilesJob.Name, "CrestApps.OrchardCore.ContentTransfer.BackgroundTasks.ImportFilesBackgroundTask");
        services.AddJob<ImportFileJob>(ImportFileJob.Name, ImportFileJob.Describe);
        services.AddJob<ExportFilesJob>(ExportFilesJob.Name, ExportFilesJob.Describe)
            .ReplaceBackgroundTask(ExportFilesJob.Name, "CrestApps.OrchardCore.ContentTransfer.BackgroundTasks.ExportFilesBackgroundTask");
        services.AddJob<ExportFileJob>(ExportFileJob.Name, ExportFileJob.Describe);
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBackgroundTask, ContentTransferUploadCleanupBackgroundTask>());

        services.AddScoped<IContentTransferEntryAdminListQueryService, DefaultContentTransferEntryAdminListQueryService>();
        services.AddScoped<IDisplayDriver<ListContentTransferEntryOptions>, ListContentTransferEntryOptionsDisplayDriver>();
        services.AddScoped<IDisplayDriver<ContentTransferEntry>, ContentTransferEntryDisplayDriver>();
        services.AddTransient<IContentTransferEntryAdminListFilterProvider, DefaultContentTransferEntryAdminListFilterProvider>();
        services.AddSingleton<IContentTransferEntryAdminListFilterParser>(sp =>
        {
            var filterProviders = sp.GetServices<IContentTransferEntryAdminListFilterProvider>();
            var builder = new QueryEngineBuilder<ContentTransferEntry>();
            foreach (var provider in filterProviders)
            {
                provider.Build(builder);
            }

            var parser = builder.Build();

            return new DefaultContentTypeEntryAdminListFilterParser(parser);
        });
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Title)]
public sealed class TitleStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPartImportHandler<TitlePart, TitlePartContentImportHandler>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Html)]
public sealed class HtmlBodyStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPartImportHandler<HtmlBodyPart, HtmlBodyPartContentImportHandler>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Markdown)]
public sealed class MarkdownStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPartImportHandler<MarkdownBodyPart, MarkdownBodyPartContentImportHandler>();
        services.AddContentFieldImportHandler<MarkdownField, MarkdownFieldImportHandler>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Alias)]
public sealed class AliasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPartImportHandler<AliasPart, AliasPartContentImportHandler>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.ArchiveLater)]
public sealed class ArchiveLaterStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPartImportHandler<ArchiveLaterPart, ArchiveLaterPartContentImportHandler>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Autoroute)]
public sealed class AutorouteStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPartImportHandler<AutoroutePart, AutoroutePartContentImportHandler>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.ContentFields)]
public sealed class ContentFieldsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentFieldImportHandler<TextField, TextFieldImportHandler>();
        services.AddContentFieldImportHandler<NumericField, NumberFieldImportHandler>();
        services.AddContentFieldImportHandler<DateField, DateFieldImportHandler>();
        services.AddContentFieldImportHandler<DateTimeField, DateTimeFieldImportHandler>();
        services.AddContentFieldImportHandler<TimeField, TimeFieldImportHandler>();
        services.AddContentFieldImportHandler<ContentPickerField, ContentPickerFieldImportHandler>();
        services.AddContentFieldImportHandler<BooleanField, BooleanFieldImportHandler>();
        services.AddContentFieldImportHandler<HtmlField, HtmlFieldImportHandler>();
        services.AddContentFieldImportHandler<MultiTextField, MultiTextFieldImportHandler>();
        services.AddContentFieldImportHandler<LinkField, LinkFieldImportHandler>();
        services.AddContentFieldImportHandler<YoutubeField, YoutubeFieldImportHandler>();
        services.AddContentFieldImportHandler<UserPickerField, UserPickerFieldImportHandler>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Liquid)]
public sealed class LiquidStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPartImportHandler<LiquidPart, LiquidPartContentImportHandler>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Media)]
public sealed class MediaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentFieldImportHandler<MediaField, MediaFieldImportHandler>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.PublishLater)]
public sealed class PublishLaterStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentPartImportHandler<PublishLaterPart, PublishLaterPartContentImportHandler>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Taxonomies)]
public sealed class TaxonomiesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentFieldImportHandler<TaxonomyField, TaxonomyFieldImportHandler>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.ContentLocalization)]
public sealed class ContentLocalizationStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentFieldImportHandler<LocalizationSetContentPickerField, LocalizationSetContentPickerFieldImportHandler>();
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Notifications)]
public sealed class NotificationsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentTransferNotificationHandler, ContentTransferNotificationHandler>();
    }
}
