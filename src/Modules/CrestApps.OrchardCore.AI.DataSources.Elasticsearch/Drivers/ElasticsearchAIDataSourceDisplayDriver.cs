using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.DataSources.Elasticsearch.Models;
using CrestApps.OrchardCore.AI.DataSources.Elasticsearch.Services;
using CrestApps.OrchardCore.AI.DataSources.Elasticsearch.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.AI.DataSources.Elasticsearch.Drivers;

internal sealed class ElasticsearchAIDataSourceDisplayDriver : DisplayDriver<AIDataSource>
{
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<ElasticsearchAIDataSourceDisplayDriver>("Connection");

    private readonly IServiceProvider _serviceProvider;
    private readonly ElasticsearchDataSourceOptions _options;
    private readonly AIDataSourceConnectionPicker _connectionPicker;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ElasticsearchAIDataSourceDisplayDriver"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="options">The global Elasticsearch data source options.</param>
    /// <param name="connectionPicker">The data connection picker.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ElasticsearchAIDataSourceDisplayDriver(
        IServiceProvider serviceProvider,
        IOptions<ElasticsearchDataSourceOptions> options,
        AIDataSourceConnectionPicker connectionPicker,
        IStringLocalizer<ElasticsearchAIDataSourceDisplayDriver> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        _options = options.Value;
        _connectionPicker = connectionPicker;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIDataSource dataSource, BuildEditorContext context)
    {
        if (!string.Equals(
            AIDataSourceExtensions.GetSourceType(dataSource),
            AIDataSourceSourceTypes.Elasticsearch,
            StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Initialize<EditElasticsearchAIDataSourceViewModel>("ElasticsearchAIDataSource_Edit", async model =>
        {
            var metadata = dataSource.GetOrCreate<ElasticsearchSourceMetadata>();
            model.DataConnectionId = AIDataSourceConnectionPicker.GetConnectionId(dataSource);
            model.CanPickDataConnection = await _connectionPicker.CanPickAsync();

            if (model.CanPickDataConnection)
            {
                model.DataConnections = await _connectionPicker.GetOptionsAsync(ElasticsearchDataConnectionSettings.ConnectorNames, model.DataConnectionId);
            }

            model.EnvironmentType = metadata.GetEnvironmentType();
            model.Url = metadata.Url;
            model.CloudId = metadata.CloudId;
            model.AuthenticationType = metadata.GetAuthenticationType();
            model.IndexName = metadata.IndexName;
            model.Username = metadata.Username;
            model.ApiKeyId = metadata.ApiKeyId;
            model.CertificateFingerprint = metadata.CertificateFingerprint;
            model.Password = dataSource.GetStoredSecret(nameof(metadata.Password), metadata.Password).ToInput();
            model.HasPassword = dataSource.GetStoredSecret(nameof(metadata.Password), metadata.Password).IsSet;
            model.ApiKey = dataSource.GetStoredSecret(nameof(metadata.ApiKey), metadata.ApiKey).ToInput();
            model.HasApiKey = dataSource.GetStoredSecret(nameof(metadata.ApiKey), metadata.ApiKey).IsSet;
            model.Base64ApiKey = dataSource.GetStoredSecret(nameof(metadata.Base64ApiKey), metadata.Base64ApiKey).ToInput();
            model.HasBase64ApiKey = dataSource.GetStoredSecret(nameof(metadata.Base64ApiKey), metadata.Base64ApiKey).IsSet;
            model.HasDefaultConnection = _options.HasConnection;
            model.UseDefaultConnection = _options.HasConnection && !HasStoredConnection(metadata) && model.DataConnectionId is null;
        }).Location(l => l.Zone("Content", "11").Card(_connectionSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIDataSource dataSource, UpdateEditorContext context)
    {
        if (!string.Equals(
            AIDataSourceExtensions.GetSourceType(dataSource),
            AIDataSourceSourceTypes.Elasticsearch,
            StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var model = new EditElasticsearchAIDataSourceViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // A data source that uses a data connection reads the URL and the credentials from the connection. Its own URL
        // and credentials stay stored, unused, so switching back to its own settings loses nothing; they are not
        // exported while the connection is used.
        var connectionId = await _connectionPicker.UpdateAsync(dataSource, model.DataConnectionId, ElasticsearchDataConnectionSettings.ConnectorNames, context, Prefix, nameof(model.DataConnectionId));

        if (connectionId is not null)
        {
            if (string.IsNullOrWhiteSpace(model.IndexName))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.IndexName), S["Elasticsearch index name is required."]);
            }

            var storedMetadata = dataSource.GetOrCreate<ElasticsearchSourceMetadata>();
            storedMetadata.IndexName = model.IndexName?.Trim();
            dataSource.Put(storedMetadata);

            return Edit(dataSource, context);
        }

        // When a connection is configured globally, the operator can opt into it and only the index
        // name is stored on the data source.
        if (_options.HasConnection && model.UseDefaultConnection)
        {
            if (string.IsNullOrWhiteSpace(model.IndexName))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.IndexName), S["Elasticsearch index name is required."]);
            }

            dataSource.Put(new ElasticsearchSourceMetadata
            {
                IndexName = model.IndexName?.Trim(),
            });
            dataSource.Remove<SecretReferences>();

            return Edit(dataSource, context);
        }

        var environmentType = NormalizeEnvironmentType(model.EnvironmentType);
        var authenticationType = NormalizeAuthenticationType(model.AuthenticationType);
        var existingMetadata = dataSource.GetOrCreate<ElasticsearchSourceMetadata>();

        if (string.Equals(environmentType, ElasticsearchSourceMetadata.SelfManagedEnvironmentType, StringComparison.OrdinalIgnoreCase) &&
            string.IsNullOrWhiteSpace(model.Url))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Url), S["Elasticsearch URL is required."]);
        }

        if (string.Equals(environmentType, ElasticsearchSourceMetadata.CloudHostedEnvironmentType, StringComparison.OrdinalIgnoreCase) &&
            string.IsNullOrWhiteSpace(model.CloudId))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.CloudId), S["Elastic Cloud ID is required."]);
        }

        if (string.IsNullOrWhiteSpace(model.IndexName))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.IndexName), S["Elasticsearch index name is required."]);
        }

        // The editor never shows a stored credential, so whoever changes the address may not know it. Moving the data source
        // to another server must not hand the credential to that server.
        var moved = IsMoved(existingMetadata, environmentType, model);

        // Only the credentials of the chosen authentication type are kept.
        var password = default(StoredSecret);
        var apiKey = default(StoredSecret);
        var base64ApiKey = default(StoredSecret);

        if (string.Equals(authenticationType, ElasticsearchSourceMetadata.BasicAuthenticationType, StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(model.Username))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Username), S["Username is required for basic authentication."]);
            }

            password = await ApplySecretAsync(context, moved, dataSource.GetStoredSecret(nameof(existingMetadata.Password), existingMetadata.Password), model.Password, nameof(model.Password), S["Password is required for basic authentication."]);
        }

        if (string.Equals(authenticationType, ElasticsearchSourceMetadata.ApiKeyAuthenticationType, StringComparison.OrdinalIgnoreCase))
        {
            apiKey = await ApplySecretAsync(context, moved, dataSource.GetStoredSecret(nameof(existingMetadata.ApiKey), existingMetadata.ApiKey), model.ApiKey, nameof(model.ApiKey), S["API key is required for API key authentication."]);
        }

        if (string.Equals(authenticationType, ElasticsearchSourceMetadata.Base64ApiKeyAuthenticationType, StringComparison.OrdinalIgnoreCase))
        {
            base64ApiKey = await ApplySecretAsync(context, moved, dataSource.GetStoredSecret(nameof(existingMetadata.Base64ApiKey), existingMetadata.Base64ApiKey), model.Base64ApiKey, nameof(model.Base64ApiKey), S["A base64 API key is required for base64 API key authentication."]);
        }

        if (string.Equals(authenticationType, ElasticsearchSourceMetadata.KeyIdAndKeyAuthenticationType, StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(model.ApiKeyId))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.ApiKeyId), S["API key ID is required for key ID and key authentication."]);
            }

            apiKey = await ApplySecretAsync(context, moved, dataSource.GetStoredSecret(nameof(existingMetadata.ApiKey), existingMetadata.ApiKey), model.ApiKey, nameof(model.ApiKey), S["API key is required for key ID and key authentication."]);
        }

        if (string.Equals(environmentType, ElasticsearchSourceMetadata.CloudHostedEnvironmentType, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(authenticationType, ElasticsearchSourceMetadata.NoneAuthenticationType, StringComparison.OrdinalIgnoreCase))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.AuthenticationType), S["Elastic Cloud connections require an authentication type and matching credentials."]);
        }

        dataSource.Put(new ElasticsearchSourceMetadata
        {
            EnvironmentType = environmentType,
            Url = string.Equals(environmentType, ElasticsearchSourceMetadata.SelfManagedEnvironmentType, StringComparison.OrdinalIgnoreCase)
                ? model.Url?.Trim()
                : null,
            CloudId = string.Equals(environmentType, ElasticsearchSourceMetadata.CloudHostedEnvironmentType, StringComparison.OrdinalIgnoreCase)
                ? model.CloudId?.Trim()
                : null,
            AuthenticationType = authenticationType,
            IndexName = model.IndexName?.Trim(),
            Username = string.Equals(authenticationType, ElasticsearchSourceMetadata.BasicAuthenticationType, StringComparison.OrdinalIgnoreCase)
                ? model.Username?.Trim()
                : null,
            Password = password.ProtectedValue,
            ApiKey = apiKey.ProtectedValue,
            Base64ApiKey = base64ApiKey.ProtectedValue,
            ApiKeyId = string.Equals(authenticationType, ElasticsearchSourceMetadata.KeyIdAndKeyAuthenticationType, StringComparison.OrdinalIgnoreCase)
                ? model.ApiKeyId?.Trim()
                : null,
            CertificateFingerprint = model.CertificateFingerprint?.Trim(),
        });
        dataSource.SetSecretName(nameof(ElasticsearchSourceMetadata.Password), password.SecretName);
        dataSource.SetSecretName(nameof(ElasticsearchSourceMetadata.ApiKey), apiKey.SecretName);
        dataSource.SetSecretName(nameof(ElasticsearchSourceMetadata.Base64ApiKey), base64ApiKey.SecretName);

        return Edit(dataSource, context);
    }

    private Task<StoredSecret> ApplySecretAsync(UpdateEditorContext context, bool moved, StoredSecret existing, SecretInputViewModel posted, string fieldName, LocalizedString requiredMessage)
        => CredentialEditor.ApplySecretAsync(context, _serviceProvider, AIDataSourceProtectionConstants.SourceSecretPurpose, existing, posted, moved, Prefix, fieldName, S, requiredMessage);

    private static bool IsMoved(ElasticsearchSourceMetadata stored, string environmentType, EditElasticsearchAIDataSourceViewModel model)
    {
        var isCloud = string.Equals(environmentType, ElasticsearchSourceMetadata.CloudHostedEnvironmentType, StringComparison.OrdinalIgnoreCase);

        // A missing address has its own validation error.
        if (!HasStoredConnection(stored) || string.IsNullOrWhiteSpace(isCloud ? model.CloudId : model.Url))
        {
            return false;
        }

        if (!string.Equals(stored.GetEnvironmentType(), environmentType, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // A Cloud ID (name:base64) names the server but is not a URL, although it can be parsed as one, so it is compared
        // as text.
        return isCloud
            ? !string.Equals(stored.CloudId?.Trim(), model.CloudId.Trim(), StringComparison.Ordinal)
            : !CredentialDestination.IsSameServer(stored.Url, model.Url);
    }

    private static bool HasStoredConnection(ElasticsearchSourceMetadata metadata)
        => !string.IsNullOrWhiteSpace(metadata.Url) || !string.IsNullOrWhiteSpace(metadata.CloudId);

    private static string NormalizeEnvironmentType(string environmentType)
    {
        return string.Equals(environmentType, ElasticsearchSourceMetadata.CloudHostedEnvironmentType, StringComparison.OrdinalIgnoreCase)
            ? ElasticsearchSourceMetadata.CloudHostedEnvironmentType
            : ElasticsearchSourceMetadata.SelfManagedEnvironmentType;
    }

    private static string NormalizeAuthenticationType(string authenticationType)
    {
        if (string.Equals(authenticationType, ElasticsearchSourceMetadata.BasicAuthenticationType, StringComparison.OrdinalIgnoreCase))
        {
            return ElasticsearchSourceMetadata.BasicAuthenticationType;
        }

        if (string.Equals(authenticationType, ElasticsearchSourceMetadata.ApiKeyAuthenticationType, StringComparison.OrdinalIgnoreCase))
        {
            return ElasticsearchSourceMetadata.ApiKeyAuthenticationType;
        }

        if (string.Equals(authenticationType, ElasticsearchSourceMetadata.Base64ApiKeyAuthenticationType, StringComparison.OrdinalIgnoreCase))
        {
            return ElasticsearchSourceMetadata.Base64ApiKeyAuthenticationType;
        }

        if (string.Equals(authenticationType, ElasticsearchSourceMetadata.KeyIdAndKeyAuthenticationType, StringComparison.OrdinalIgnoreCase))
        {
            return ElasticsearchSourceMetadata.KeyIdAndKeyAuthenticationType;
        }

        return ElasticsearchSourceMetadata.NoneAuthenticationType;
    }
}
