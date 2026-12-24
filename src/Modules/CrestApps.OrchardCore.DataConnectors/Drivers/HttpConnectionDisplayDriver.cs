using CrestApps.Core;
using CrestApps.OrchardCore.DataConnectors.Connectors.Files;
using CrestApps.OrchardCore.DataConnectors.Connectors.Http;
using CrestApps.OrchardCore.DataConnectors.Http;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.DataConnectors.Services;
using CrestApps.OrchardCore.DataConnectors.ViewModels;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.DataConnectors.Drivers;

/// <summary>
/// Edits the server, authentication and headers of the HTTP-based connections: HTTP APIs and Elasticsearch. Secrets
/// are write-only: an empty box keeps the stored secret.
/// </summary>
internal sealed class HttpConnectionDisplayDriver : DisplayDriver<DataConnection>
{
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<HttpConnectionDisplayDriver>("Connection");
    private static readonly LocalizationSource _authenticationSource = LocalizationSource.Create<HttpConnectionDisplayDriver>("Authentication");

    private readonly IDataConnectionSecretManager _secretManager;
    private readonly DataConnectionEditor _editor;

    internal readonly IStringLocalizer S;

    public HttpConnectionDisplayDriver(
        IDataConnectionSecretManager secretManager,
        DataConnectionEditor editor,
        IStringLocalizer<HttpConnectionDisplayDriver> stringLocalizer)
    {
        _secretManager = secretManager;
        _editor = editor;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(DataConnection connection, BuildEditorContext context)
    {
        if (!Applies(connection))
        {
            return null;
        }

        // The connection's own settings are two cards: where it connects, and how it signs in. Both are copies of the
        // connection's values, so the fields keep posting under the same prefix.
        return Combine(
            Initialize<HttpConnectionViewModel>("HttpConnection_Edit", model => FillValues(model, connection, context))
                .Location(l => l.Zone("Content", "5").Card(_connectionSource, "20")),
            Initialize<HttpConnectionViewModel>("HttpConnectionAuthentication_Edit", model => FillValues(model, connection, context))
                .Location(l => l.Zone("Content", "6").Card(_authenticationSource, "30")));
    }

    private void FillValues(HttpConnectionViewModel model, DataConnection connection, BuildEditorContext context)
    {
            var settings = connection.GetOrCreate<HttpConnectionSettings>();
            var authentication = settings.Authentication ?? new HttpAuthenticationSettings();
            var isElasticsearch = DataConnectionEditor.IsElasticsearch(connection);

            model.BaseUrl = settings.BaseUrl;
            model.TimeoutSeconds = settings.TimeoutSeconds;
            model.Headers = string.Join(Environment.NewLine, (settings.Headers ?? []).Select(header => $"{header.Name}: {header.Value}"));
            model.AuthenticationType = authentication.Type;
            model.ApiKeyName = isElasticsearch && context.IsNew ? "Authorization" : authentication.ApiKeyName;
            model.ApiKeyLocation = authentication.ApiKeyLocation;
            model.ApiKeyPrefix = isElasticsearch && context.IsNew ? "ApiKey " : authentication.ApiKeyPrefix;
            model.UserName = authentication.UserName;
            model.TokenUrl = authentication.TokenUrl;
            model.Authority = authentication.Authority;
            model.ClientId = authentication.ClientId;
            model.Scope = authentication.Scope;
            model.Audience = authentication.Audience;
            model.GrantType = authentication.GrantType;
            model.ClientAuthentication = authentication.ClientAuthentication;
            model.HasApiKey = _secretManager.Has(connection, HttpAuthenticationSecrets.ApiKey);
            model.HasPassword = _secretManager.Has(connection, HttpAuthenticationSecrets.Password);
            model.HasBearerToken = _secretManager.Has(connection, HttpAuthenticationSecrets.BearerToken);
            model.HasClientSecret = _secretManager.Has(connection, HttpAuthenticationSecrets.ClientSecret);
            model.IsElasticsearch = isElasticsearch;
            model.AuthenticationTypes = GetAuthenticationTypes(isElasticsearch);
    }

    public override async Task<IDisplayResult> UpdateAsync(DataConnection connection, UpdateEditorContext context)
    {
        if (!Applies(connection))
        {
            return null;
        }

        var model = new HttpConnectionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        // A stored secret was given for one host and one way of signing in. When the connection now sends its requests or
        // its token requests to another host, or signs in another way, the secrets are dropped and must be entered again,
        // so an edit can't hand them to a new server.
        var dropped = SendsSecretsElsewhere(connection.GetOrCreate<HttpConnectionSettings>(), model.BaseUrl, model.TokenUrl, model.Authority, model.AuthenticationType, model.GrantType);
        var droppedPassword = dropped && _secretManager.Has(connection, HttpAuthenticationSecrets.Password);
        var droppedClientSecret = dropped && _secretManager.Has(connection, HttpAuthenticationSecrets.ClientSecret);

        if (dropped)
        {
            foreach (var secret in new[] { HttpAuthenticationSecrets.ApiKey, HttpAuthenticationSecrets.Password, HttpAuthenticationSecrets.BearerToken, HttpAuthenticationSecrets.ClientSecret })
            {
                _secretManager.Remove(connection, secret);
            }
        }

        _editor.ApplyHttp(connection, model, (key, message) => context.Updater.ModelState.AddModelError(Prefix, key, message));

        _secretManager.Set(connection, HttpAuthenticationSecrets.ApiKey, model.ApiKey?.Trim());
        _secretManager.Set(connection, HttpAuthenticationSecrets.Password, model.Password);
        _secretManager.Set(connection, HttpAuthenticationSecrets.BearerToken, model.BearerToken?.Trim());
        _secretManager.Set(connection, HttpAuthenticationSecrets.ClientSecret, model.ClientSecret);

        ValidateSecrets(connection, model, droppedPassword, droppedClientSecret, context.Updater.ModelState);

        return Edit(connection, context);
    }

    private void ValidateSecrets(DataConnection connection, HttpConnectionViewModel model, bool droppedPassword, bool droppedClientSecret, Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary modelState)
    {
        if (model.AuthenticationType == HttpAuthenticationType.ApiKey && !_secretManager.Has(connection, HttpAuthenticationSecrets.ApiKey))
        {
            modelState.AddModelError(Prefix, nameof(model.ApiKey), S["The API key is required."]);
        }

        if (model.AuthenticationType == HttpAuthenticationType.Bearer && !_secretManager.Has(connection, HttpAuthenticationSecrets.BearerToken))
        {
            modelState.AddModelError(Prefix, nameof(model.BearerToken), S["The bearer token is required."]);
        }

        // A password or client secret the edit dropped, and the connection still signs in with, must be entered again:
        // without this the connection saved with no secret and failed on its next request.
        var usesOAuth = model.AuthenticationType is HttpAuthenticationType.OAuth2 or HttpAuthenticationType.OpenIdConnect;
        var signsInWithPassword = model.AuthenticationType == HttpAuthenticationType.Basic || (usesOAuth && model.GrantType == OAuthGrantType.Password);

        if (droppedPassword && signsInWithPassword && !_secretManager.Has(connection, HttpAuthenticationSecrets.Password))
        {
            modelState.AddModelError(Prefix, nameof(model.Password), S["Enter the password again: it was cleared because the connection now sends it to another server or signs in another way."]);
        }

        if (droppedClientSecret && usesOAuth && !_secretManager.Has(connection, HttpAuthenticationSecrets.ClientSecret))
        {
            modelState.AddModelError(Prefix, nameof(model.ClientSecret), S["Enter the client secret again: it was cleared because the connection now sends it to another server or signs in another way."]);
        }
    }

    private static bool Applies(DataConnection connection)
        => string.Equals(connection.Connector, HttpApiDataConnector.Name, StringComparison.OrdinalIgnoreCase) || DataConnectionEditor.IsElasticsearch(connection);

    private SelectListItem[] GetAuthenticationTypes(bool isElasticsearch)
    {
        var types = new List<SelectListItem>
        {
            new(S["None"], nameof(HttpAuthenticationType.None)),
            new(S["API key"], nameof(HttpAuthenticationType.ApiKey)),
            new(S["Basic (user name and password)"], nameof(HttpAuthenticationType.Basic)),
            new(S["Bearer token"], nameof(HttpAuthenticationType.Bearer)),
        };

        if (!isElasticsearch)
        {
            types.Add(new(S["OAuth 2.0 (token endpoint)"], nameof(HttpAuthenticationType.OAuth2)));
            types.Add(new(S["OpenID Connect (discovery)"], nameof(HttpAuthenticationType.OpenIdConnect)));
        }

        return [.. types];
    }

    /// <summary>
    /// Gets whether the posted connection sends its requests, or its token requests, to another origin than the stored
    /// one, or signs in another way, for a connection that was saved before. A token endpoint or issuer set where there
    /// was none counts as another origin: a Basic password or an issuer's client secret would otherwise be posted to it.
    /// </summary>
    internal static bool SendsSecretsElsewhere(HttpConnectionSettings stored, string baseUrl, string tokenUrl, string authority)
        => SendsSecretsElsewhere(stored, baseUrl, tokenUrl, authority, stored?.Authentication?.Type ?? default, stored?.Authentication?.GrantType ?? default);

    /// <inheritdoc cref="SendsSecretsElsewhere(HttpConnectionSettings, string, string, string)"/>
    internal static bool SendsSecretsElsewhere(HttpConnectionSettings stored, string baseUrl, string tokenUrl, string authority, HttpAuthenticationType type, OAuthGrantType grantType)
    {
        if (stored is null || string.IsNullOrWhiteSpace(stored.BaseUrl))
        {
            return false;
        }

        var authentication = stored.Authentication ?? new HttpAuthenticationSettings();

        return authentication.Type != type ||
            authentication.GrantType != grantType ||
            !SameOrigin(stored.BaseUrl, baseUrl) ||
            !SameOrigin(authentication.TokenUrl, tokenUrl) ||
            !SameOrigin(authentication.Authority, authority);
    }

    private static bool SameOrigin(string stored, string posted)
    {
        if (string.IsNullOrWhiteSpace(stored))
        {
            return string.IsNullOrWhiteSpace(posted);
        }

        return Uri.TryCreate(stored.Trim(), UriKind.Absolute, out var before) &&
            Uri.TryCreate(posted?.Trim(), UriKind.Absolute, out var after) &&
            Uri.Compare(before, after, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;
    }
}

/// <summary>
/// Edits the folder of a media files connection.
/// </summary>
internal sealed class MediaFilesConnectionDisplayDriver : DisplayDriver<DataConnection>
{
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<MediaFilesConnectionDisplayDriver>("Connection");

    private readonly DataConnectionEditor _editor;

    internal readonly IStringLocalizer S;

    public MediaFilesConnectionDisplayDriver(
        DataConnectionEditor editor,
        IStringLocalizer<MediaFilesConnectionDisplayDriver> stringLocalizer)
    {
        _editor = editor;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(DataConnection connection, BuildEditorContext context)
    {
        if (!Applies(connection))
        {
            return null;
        }

        return Initialize<MediaFilesConnectionViewModel>("MediaFilesConnection_Edit", model =>
        {
            model.Folder = connection.GetOrCreate<MediaFilesConnectionSettings>().Folder;
        }).Location(l => l.Zone("Content", "5").Card(_connectionSource, "20"));
    }

    public override async Task<IDisplayResult> UpdateAsync(DataConnection connection, UpdateEditorContext context)
    {
        if (!Applies(connection))
        {
            return null;
        }

        var model = new MediaFilesConnectionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        _editor.ApplyMediaFiles(connection, model, (key, message) => context.Updater.ModelState.AddModelError(Prefix, key, message));

        return Edit(connection, context);
    }

    private static bool Applies(DataConnection connection)
        => string.Equals(connection.Connector, MediaFilesDataConnector.Name, StringComparison.OrdinalIgnoreCase);
}
