using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.AI.DataSources.PostgreSQL.Models;
using CrestApps.OrchardCore.AI.DataSources.PostgreSQL.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.DataSources.PostgreSQL.Drivers;

internal sealed class PostgreSQLAIDataSourceDisplayDriver : DisplayDriver<AIDataSource>
{
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<PostgreSQLAIDataSourceDisplayDriver>("Connection");

    private readonly IServiceProvider _serviceProvider;
    private readonly PostgreSQLDataSourceOptions _options;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="PostgreSQLAIDataSourceDisplayDriver"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="options">The global PostgreSQL data source options.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public PostgreSQLAIDataSourceDisplayDriver(
        IServiceProvider serviceProvider,
        IOptions<PostgreSQLDataSourceOptions> options,
        IStringLocalizer<PostgreSQLAIDataSourceDisplayDriver> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        _options = options.Value;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIDataSource dataSource, BuildEditorContext context)
    {
        if (!string.Equals(
            AIDataSourceExtensions.GetSourceType(dataSource),
            AIDataSourceSourceTypes.PostgreSQL,
            StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Initialize<EditPostgreSQLAIDataSourceViewModel>("PostgreSQLAIDataSource_Edit", model =>
        {
            var metadata = dataSource.GetOrCreate<PostgreSQLSourceMetadata>();
            model.TableName = metadata.TableName;

            var connectionString = dataSource.GetStoredSecret(nameof(metadata.ConnectionString), metadata.ConnectionString);
            model.ConnectionString = connectionString.ToInput();
            model.HasConnectionString = connectionString.IsSet;
            model.HasDefaultConnectionString = HasDefaultConnectionString;
            model.UseDefaultConnectionString = HasDefaultConnectionString && !model.HasConnectionString;
        }).Location(l => l.Zone("Content", "11").Card(_connectionSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIDataSource dataSource, UpdateEditorContext context)
    {
        if (!string.Equals(
            AIDataSourceExtensions.GetSourceType(dataSource),
            AIDataSourceSourceTypes.PostgreSQL,
            StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var model = new EditPostgreSQLAIDataSourceViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var existingMetadata = dataSource.GetOrCreate<PostgreSQLSourceMetadata>();

        if (string.IsNullOrWhiteSpace(model.TableName))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.TableName), S["PostgreSQL table name is required."]);
        }

        // When a connection string is configured globally, the operator can opt into it and no
        // connection string is stored on the data source.
        var useDefaultConnectionString = HasDefaultConnectionString && model.UseDefaultConnectionString;

        StoredSecret connectionString = default;

        if (!useDefaultConnectionString)
        {
            connectionString = await _serviceProvider.ApplySecretAsync(AIDataSourceProtectionConstants.SourceSecretPurpose, dataSource.GetStoredSecret(nameof(existingMetadata.ConnectionString), existingMetadata.ConnectionString), model.ConnectionString, context.Updater.ModelState, $"{Prefix}.{nameof(model.ConnectionString)}");

            if (!connectionString.IsSet)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.ConnectionString), HasDefaultConnectionString
                    ? S["Provide a PostgreSQL connection string or use the globally configured one."]
                    : S["PostgreSQL connection string is required."]);
            }
        }

        dataSource.Put(new PostgreSQLSourceMetadata
        {
            TableName = model.TableName?.Trim(),
            ConnectionString = connectionString.ProtectedValue,
        });
        dataSource.SetSecretName(nameof(PostgreSQLSourceMetadata.ConnectionString), connectionString.SecretName);

        return Edit(dataSource, context);
    }

    private bool HasDefaultConnectionString
        => !string.IsNullOrWhiteSpace(_options.ConnectionString);
}
