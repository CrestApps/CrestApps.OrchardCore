using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core.Extensions;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.DataSources.AzureAI.Services;
using CrestApps.OrchardCore.AI.DataSources.AzureAI.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.DataSources.AzureAI.Drivers;

internal sealed class AzureAISearchAIDataSourceDisplayDriver : DisplayDriver<AIDataSource>
{
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<AzureAISearchAIDataSourceDisplayDriver>("Connection");

    private readonly IServiceProvider _serviceProvider;
    private readonly AIDataSourceConnectionPicker _connectionPicker;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AzureAISearchAIDataSourceDisplayDriver"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="connectionPicker">The data connection picker.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AzureAISearchAIDataSourceDisplayDriver(
        IServiceProvider serviceProvider,
        AIDataSourceConnectionPicker connectionPicker,
        IStringLocalizer<AzureAISearchAIDataSourceDisplayDriver> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        _connectionPicker = connectionPicker;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIDataSource dataSource, BuildEditorContext context)
    {
        if (!string.Equals(
            AIDataSourceExtensions.GetSourceType(dataSource),
            AIDataSourceSourceTypes.AzureAISearch,
            StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return Initialize<EditAzureAISearchAIDataSourceViewModel>("AzureAISearchAIDataSource_Edit", async model =>
        {
            var metadata = dataSource.GetOrCreate<AzureAISearchSourceMetadata>();
            model.DataConnectionId = AIDataSourceConnectionPicker.GetConnectionId(dataSource);
            model.CanPickDataConnection = await _connectionPicker.CanPickAsync();

            if (model.CanPickDataConnection)
            {
                model.DataConnections = await _connectionPicker.GetOptionsAsync(AzureAISearchDataConnectionClient.ConnectorNames, model.DataConnectionId);
            }

            model.Endpoint = metadata.Endpoint;
            model.AuthenticationType = metadata.GetAuthenticationType();
            model.IndexName = metadata.IndexName;
            model.IdentityClientId = metadata.IdentityClientId;

            var apiKey = dataSource.GetStoredSecret(nameof(metadata.ApiKey), metadata.ApiKey);
            model.ApiKey = apiKey.ToInput();
            model.HasApiKey = apiKey.IsSet;
        }).Location(l => l.Zone("Content", "11").Card(_connectionSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIDataSource dataSource, UpdateEditorContext context)
    {
        if (!string.Equals(
            AIDataSourceExtensions.GetSourceType(dataSource),
            AIDataSourceSourceTypes.AzureAISearch,
            StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var model = new EditAzureAISearchAIDataSourceViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // A data source that uses a data connection reads the endpoint and the key from the connection. Its own endpoint
        // and key stay stored, unused, so switching back to its own settings loses nothing; they are not exported while
        // the connection is used.
        var connectionId = await _connectionPicker.UpdateAsync(dataSource, model.DataConnectionId, AzureAISearchDataConnectionClient.ConnectorNames, context, Prefix, nameof(model.DataConnectionId));

        if (connectionId is not null)
        {
            if (string.IsNullOrWhiteSpace(model.IndexName))
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.IndexName), S["Azure AI Search index name is required."]);
            }

            var storedMetadata = dataSource.GetOrCreate<AzureAISearchSourceMetadata>();
            storedMetadata.IndexName = model.IndexName?.Trim();
            dataSource.Put(storedMetadata);

            return Edit(dataSource, context);
        }

        var authenticationType = string.Equals(
            model.AuthenticationType,
            AzureAISearchSourceMetadata.ManagedIdentityAuthenticationType,
            StringComparison.OrdinalIgnoreCase)
            ? AzureAISearchSourceMetadata.ManagedIdentityAuthenticationType
            : string.Equals(
                model.AuthenticationType,
                AzureAISearchSourceMetadata.DefaultAuthenticationType,
                StringComparison.OrdinalIgnoreCase)
                ? AzureAISearchSourceMetadata.DefaultAuthenticationType
                : AzureAISearchSourceMetadata.ApiKeyAuthenticationType;
        var existingMetadata = dataSource.GetOrCreate<AzureAISearchSourceMetadata>();

        if (string.IsNullOrWhiteSpace(model.Endpoint))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["Azure AI Search endpoint is required."]);
        }

        if (string.IsNullOrWhiteSpace(model.IndexName))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.IndexName), S["Azure AI Search index name is required."]);
        }

        var apiKey = default(StoredSecret);

        if (string.Equals(authenticationType, AzureAISearchSourceMetadata.ApiKeyAuthenticationType, StringComparison.OrdinalIgnoreCase))
        {
            // The editor never shows the stored key, so whoever changes the address may not know it. Moving the data
            // source to another server must not hand the key to that server.
            var moved = !string.IsNullOrWhiteSpace(model.Endpoint) && !CredentialDestination.IsSameServer(existingMetadata.Endpoint, model.Endpoint);

            apiKey = await CredentialEditor.ApplySecretAsync(
                context,
                _serviceProvider,
                AIDataSourceProtectionConstants.SourceSecretPurpose,
                dataSource.GetStoredSecret(nameof(existingMetadata.ApiKey), existingMetadata.ApiKey),
                model.ApiKey,
                moved,
                Prefix,
                nameof(model.ApiKey),
                S,
                S["Azure AI Search API key is required."]);
        }

        dataSource.Put(new AzureAISearchSourceMetadata
        {
            Endpoint = model.Endpoint?.Trim(),
            AuthenticationType = authenticationType,
            IndexName = model.IndexName?.Trim(),
            IdentityClientId = string.Equals(authenticationType, AzureAISearchSourceMetadata.ApiKeyAuthenticationType, StringComparison.OrdinalIgnoreCase)
                ? null
                : model.IdentityClientId?.Trim(),
            ApiKey = apiKey.ProtectedValue,
        });
        dataSource.SetSecretName(nameof(AzureAISearchSourceMetadata.ApiKey), apiKey.SecretName);

        return Edit(dataSource, context);
    }
}
