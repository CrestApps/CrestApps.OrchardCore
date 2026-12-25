using System.Text.Json;
using CrestApps.Core;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tooling.Instances;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore.Secrets;

namespace CrestApps.OrchardCore.AI.Tools.Drivers;

/// <summary>
/// Display driver that captures the settings specific to the built-in HTTP API request tool instance
/// source, such as the base URL, HTTP method, static headers, timeout, and the authentication strategy
/// with its dependent credential fields.
/// </summary>
internal sealed class HttpApiRequestToolInstanceDisplayDriver : DisplayDriver<AIToolInstance>
{
    private static readonly LocalizationSource _requestSource = LocalizationSource.Create<HttpApiRequestToolInstanceDisplayDriver>("Request");
    private static readonly LocalizationSource _authenticationSource = LocalizationSource.Create<HttpApiRequestToolInstanceDisplayDriver>("Authentication");

    private static readonly string[] _httpMethods = ["GET", "POST", "PUT", "PATCH", "DELETE"];

    private readonly IServiceProvider _serviceProvider;
    private readonly IAIEndpointPolicy _endpointPolicy;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="HttpApiRequestToolInstanceDisplayDriver"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="endpointPolicy">The policy that keeps the base URL and token endpoint off the site's own network.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public HttpApiRequestToolInstanceDisplayDriver(
        IServiceProvider serviceProvider,
        IAIEndpointPolicy endpointPolicy,
        IStringLocalizer<HttpApiRequestToolInstanceDisplayDriver> stringLocalizer)
    {
        _serviceProvider = serviceProvider;
        _endpointPolicy = endpointPolicy;
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIToolInstance instance, BuildEditorContext context)
    {
        if (!IsHttpApiRequestSource(instance))
        {
            return null;
        }

        return Combine(
            Initialize<HttpApiRequestToolInstanceViewModel>("HttpApiRequestToolInstance_Edit", model => Populate(instance, model))
                .Location(l => l.Zone("Content", "5").Card(_requestSource, "20")),
            Initialize<HttpApiRequestToolInstanceViewModel>("HttpApiRequestToolInstanceAuthentication_Edit", model => Populate(instance, model))
                .Location(l => l.Zone("Content", "5").Card(_authenticationSource, "30")));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIToolInstance instance, UpdateEditorContext context)
    {
        if (!IsHttpApiRequestSource(instance))
        {
            return null;
        }

        var model = new HttpApiRequestToolInstanceViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (string.IsNullOrWhiteSpace(model.BaseUrl))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.BaseUrl), S["The base URL is required."]);
        }
        else if (!Uri.TryCreate(model.BaseUrl.Trim(), UriKind.Absolute, out var baseUrl) ||
            (baseUrl.Scheme != Uri.UriSchemeHttp && baseUrl.Scheme != Uri.UriSchemeHttps))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.BaseUrl), S["The base URL must be an absolute HTTP or HTTPS URL."]);
        }
        else if (!_endpointPolicy.IsAllowed(model.BaseUrl))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.BaseUrl), S["This address is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections."]);
        }

        if (model.TimeoutSeconds.HasValue && model.TimeoutSeconds.Value <= 0)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.TimeoutSeconds), S["The timeout must be greater than zero."]);
        }

        if (!TryParseHeaders(model.DefaultHeaders, out var headers))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.DefaultHeaders), S["The default headers must be a valid JSON object of header names and values."]);
        }

        var existing = instance.GetOrCreate<HttpApiRequestToolSettings>();

        // The editor never shows a stored credential, so whoever changes the address may not know it. Moving the tool to
        // another server must not hand the credential to that server.
        var moved = ToolInstanceCredentialServers.HasMoved(existing, model.BaseUrl, model.AuthenticationType, model.TokenEndpoint);
        var passwordMoved = ToolInstanceCredentialServers.HasPasswordMoved(existing, model.BaseUrl, model.AuthenticationType, model.TokenEndpoint);

        if (ToolInstanceCredentialServers.HaveParametersMoved(existing, model.BaseUrl))
        {
            // The parameters' own editor runs after this one. A secret it finds no value for has to be entered again.
            ToolInstanceCredentialServers.RemoveSecretParameters(instance);
        }

        var settings = new HttpApiRequestToolSettings
        {
            BaseUrl = model.BaseUrl?.Trim(),
            HttpMethod = string.IsNullOrWhiteSpace(model.HttpMethod) ? "GET" : model.HttpMethod.Trim().ToUpperInvariant(),
            TimeoutSeconds = model.TimeoutSeconds,
            DefaultHeaders = headers,
            AllowModelProvidedPath = model.AllowModelProvidedPath,
            AllowModelProvidedQuery = model.AllowModelProvidedQuery,
            AllowModelProvidedBody = model.AllowModelProvidedBody,
            AuthenticationType = model.AuthenticationType,
        };

        // Only the credentials of the chosen authentication type are kept.
        var apiKey = default(StoredSecret);
        var bearerToken = default(StoredSecret);
        var password = default(StoredSecret);
        var clientSecret = default(StoredSecret);
        var existingPassword = instance.GetStoredSecret(nameof(existing.Password), existing.Password);
        var existingClientSecret = instance.GetStoredSecret(nameof(existing.ClientSecret), existing.ClientSecret);

        switch (model.AuthenticationType)
        {
            case HttpApiRequestAuthenticationType.ApiKey:
                settings.ApiKeyHeaderName = string.IsNullOrWhiteSpace(model.ApiKeyHeaderName)
                    ? "X-Api-Key"
                    : model.ApiKeyHeaderName.Trim();
                apiKey = await ApplySecretAsync(context, moved, instance.GetStoredSecret(nameof(existing.ApiKey), existing.ApiKey), model.ApiKey, nameof(model.ApiKey));

                if (!apiKey.IsSet)
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.ApiKey), S["The API key is required."]);
                }

                break;
            case HttpApiRequestAuthenticationType.Bearer:
                bearerToken = await ApplySecretAsync(context, moved, instance.GetStoredSecret(nameof(existing.BearerToken), existing.BearerToken), model.BearerToken, nameof(model.BearerToken));

                if (!bearerToken.IsSet)
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.BearerToken), S["The bearer token is required."]);
                }

                break;
            case HttpApiRequestAuthenticationType.Basic:
                settings.Username = model.Username?.Trim();
                password = await ApplySecretAsync(context, passwordMoved, existingPassword, model.Password, nameof(model.Password), model.RemovePassword);

                if (string.IsNullOrEmpty(settings.Username))
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.Username), S["The username is required."]);
                }

                if (!password.IsSet)
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.Password), S["The password is required."]);
                }

                break;
            case HttpApiRequestAuthenticationType.OAuth2:
                settings.TokenEndpoint = model.TokenEndpoint?.Trim();
                settings.ClientId = model.ClientId?.Trim();
                clientSecret = await ApplySecretAsync(context, moved, existingClientSecret, model.ClientSecret, nameof(model.ClientSecret), model.RemoveClientSecret);
                settings.Username = model.Username?.Trim();
                password = await ApplySecretAsync(context, passwordMoved, existingPassword, model.Password, nameof(model.Password), model.RemovePassword);
                settings.Scope = model.Scope?.Trim();

                if (string.IsNullOrEmpty(settings.TokenEndpoint))
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.TokenEndpoint), S["The token endpoint is required."]);
                }
                else if (!_endpointPolicy.IsAllowed(settings.TokenEndpoint))
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.TokenEndpoint), S["This address is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections."]);
                }

                if (string.IsNullOrEmpty(settings.ClientId))
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.ClientId), S["The client ID is required."]);
                }

                break;
        }

        settings.ApiKey = apiKey.ProtectedValue;
        settings.BearerToken = bearerToken.ProtectedValue;
        settings.Password = password.ProtectedValue;
        settings.ClientSecret = clientSecret.ProtectedValue;

        instance.Put(settings);
        instance.SetSecretName(nameof(settings.ApiKey), apiKey.SecretName);
        instance.SetSecretName(nameof(settings.BearerToken), bearerToken.SecretName);
        instance.SetSecretName(nameof(settings.Password), password.SecretName);
        instance.SetSecretName(nameof(settings.ClientSecret), clientSecret.SecretName);

        // The access token the tool keeps was issued for the credentials and the server it had before.
        if (moved || password != existingPassword || clientSecret != existingClientSecret)
        {
            instance.Remove<HttpApiRequestTokenState>();
        }

        return Edit(instance, context);
    }

    private static bool IsHttpApiRequestSource(AIToolInstance instance)
        => string.Equals(instance.Source, HttpApiRequestToolConstants.SourceName, StringComparison.OrdinalIgnoreCase);

    private Task<StoredSecret> ApplySecretAsync(UpdateEditorContext context, bool moved, StoredSecret existing, SecretInputViewModel posted, string fieldName, bool remove = false)
        => CredentialEditor.ApplySecretAsync(context, _serviceProvider, HttpApiRequestToolConstants.DataProtectionPurpose, existing, posted, moved, Prefix, fieldName, S, remove: remove);

    private static string SerializeHeaders(Dictionary<string, string> headers)
    {
        if (headers is null || headers.Count == 0)
        {
            return null;
        }

        return JsonSerializer.Serialize(headers, JsonSerializerOptions.Web);
    }

    private static bool TryParseHeaders(string value, out Dictionary<string, string> headers)
    {
        headers = null;

        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(value);

            if (parsed is null || parsed.Count == 0)
            {
                return true;
            }

            headers = parsed;

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static IEnumerable<SelectListItem> GetHttpMethods()
    {
        foreach (var method in _httpMethods)
        {
            yield return new SelectListItem(method, method);
        }
    }

    private IEnumerable<SelectListItem> GetAuthenticationTypes() =>
    [
        new SelectListItem(S["None"], nameof(HttpApiRequestAuthenticationType.None)),
        new SelectListItem(S["API key"], nameof(HttpApiRequestAuthenticationType.ApiKey)),
        new SelectListItem(S["Bearer token"], nameof(HttpApiRequestAuthenticationType.Bearer)),
        new SelectListItem(S["Basic"], nameof(HttpApiRequestAuthenticationType.Basic)),
        new SelectListItem(S["OAuth 2.0"], nameof(HttpApiRequestAuthenticationType.OAuth2)),
    ];

    private void Populate(AIToolInstance instance, HttpApiRequestToolInstanceViewModel model)
    {
        var settings = instance.GetOrCreate<HttpApiRequestToolSettings>();

        model.BaseUrl = settings.BaseUrl;
        model.HttpMethod = string.IsNullOrEmpty(settings.HttpMethod) ? "GET" : settings.HttpMethod;
        model.TimeoutSeconds = settings.TimeoutSeconds;
        model.DefaultHeaders = SerializeHeaders(settings.DefaultHeaders);
        model.AllowModelProvidedPath = settings.AllowModelProvidedPath;
        model.AllowModelProvidedQuery = settings.AllowModelProvidedQuery;
        model.AllowModelProvidedBody = settings.AllowModelProvidedBody;
        model.AuthenticationType = settings.AuthenticationType;
        model.ApiKeyHeaderName = string.IsNullOrEmpty(settings.ApiKeyHeaderName) ? "X-Api-Key" : settings.ApiKeyHeaderName;
        model.Username = settings.Username;
        model.TokenEndpoint = settings.TokenEndpoint;
        model.ClientId = settings.ClientId;
        model.Scope = settings.Scope;

        var apiKey = instance.GetStoredSecret(nameof(settings.ApiKey), settings.ApiKey);
        model.ApiKey = apiKey.ToInput();
        model.HasApiKey = apiKey.IsSet;

        var bearerToken = instance.GetStoredSecret(nameof(settings.BearerToken), settings.BearerToken);
        model.BearerToken = bearerToken.ToInput();
        model.HasBearerToken = bearerToken.IsSet;

        var password = instance.GetStoredSecret(nameof(settings.Password), settings.Password);
        model.Password = password.ToInput();
        model.HasPassword = password.IsSet;

        var clientSecret = instance.GetStoredSecret(nameof(settings.ClientSecret), settings.ClientSecret);
        model.ClientSecret = clientSecret.ToInput();
        model.HasClientSecret = clientSecret.IsSet;

        model.HttpMethods = GetHttpMethods();
        model.AuthenticationTypes = GetAuthenticationTypes();
    }
}
