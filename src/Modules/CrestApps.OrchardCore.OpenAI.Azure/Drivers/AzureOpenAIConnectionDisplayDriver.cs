using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.OpenAI.Azure;
using CrestApps.Core.Azure.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Core.Security;
using CrestApps.OrchardCore.OpenAI.Azure.ViewModels;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.OpenAI.Azure.Drivers;

internal sealed class AzureOpenAIConnectionDisplayDriver : DisplayDriver<AIProviderConnection>
{
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<AzureOpenAIConnectionDisplayDriver>("Connection");
    private static readonly LocalizationSource _authenticationSource = LocalizationSource.Create<AzureOpenAIConnectionDisplayDriver>("Authentication");

    private readonly IDataProtectionProvider _dataProtectionProvider;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AzureOpenAIConnectionDisplayDriver"/> class.
    /// </summary>
    /// <param name="dataProtectionProvider">The data protection provider.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AzureOpenAIConnectionDisplayDriver(
        IDataProtectionProvider dataProtectionProvider,
        IStringLocalizer<AzureOpenAIConnectionDisplayDriver> stringLocalizer)
    {
        _dataProtectionProvider = dataProtectionProvider;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIProviderConnection connection, BuildEditorContext context)
    {
        if (!string.Equals(connection.ClientName, AzureOpenAIConstants.ClientName, StringComparison.Ordinal))
        {
            return null;
        }

        return Combine(
            Initialize<AzureOpenAIConnectionViewModel>("AzureOpenAIConnection_Edit", model => Populate(connection, model))
                .Location(l => l.Zone("Content", "5").Card(_connectionSource, "20")),
            Initialize<AzureOpenAIConnectionViewModel>("AzureOpenAIAuthentication_Edit", model => Populate(connection, model))
                .Location(l => l.Zone("Content", "5.1").Card(_authenticationSource, "30")));
    }

    private void Populate(AIProviderConnection connection, AzureOpenAIConnectionViewModel model)
    {
        var metadata = connection.GetOrCreate<AzureConnectionMetadata>();

        model.Endpoint = metadata.Endpoint?.ToString();
        model.AuthenticationTypes =
        [
            new (S["Default authentication"], nameof(AzureAuthenticationType.Default)),
                new (S["Managed identity"], nameof(AzureAuthenticationType.ManagedIdentity)),
                new (S["API key"], nameof(AzureAuthenticationType.ApiKey)),
            ];

        model.AuthenticationType = metadata.AuthenticationType;
        model.HasApiKey = ProtectedSettingExtensions.HasSecret(metadata.ApiKey);
        model.IdentityId = metadata.IdentityId;
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProviderConnection connection, UpdateEditorContext context)
    {
        if (!string.Equals(connection.ClientName, AzureOpenAIConstants.ClientName, StringComparison.Ordinal))
        {
            return null;
        }

        var model = new AzureOpenAIConnectionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var metadata = connection.GetOrCreate<AzureConnectionMetadata>();
        var currentAddress = metadata.Endpoint?.ToString();

        if (model.Endpoint is null || !Uri.TryCreate(model.Endpoint, UriKind.Absolute, out var uri))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["Endpoint is required field."]);
        }
        else
        {
            metadata.Endpoint = uri;
        }

        metadata.AuthenticationType = model.AuthenticationType;

        var trimmedIdentityId = model.IdentityId?.Trim();
        metadata.IdentityId = string.IsNullOrEmpty(trimmedIdentityId) ? null : trimmedIdentityId;

        // The editor never shows the stored key, so whoever changes the address may not know it. Moving the connection to
        // another server must not hand the key to that server. A connection that signs in another way sends no key, so the
        // key of the previous server is dropped without asking for it.
        var moved = !CredentialDestination.IsSameServer(currentAddress, metadata.Endpoint?.ToString());
        var usesApiKey = model.AuthenticationType == AzureAuthenticationType.ApiKey;

        metadata.ApiKey = CredentialEditor.ApplySecret(
            context,
            _dataProtectionProvider,
            AIConstants.ConnectionProtectorName,
            moved && !usesApiKey ? null : metadata.ApiKey,
            model.ApiKey,
            moved,
            Prefix,
            nameof(model.ApiKey),
            S,
            usesApiKey ? S["API key is required field."] : null);

        connection.Put(metadata);

        return Edit(connection, context);
    }
}
