using CrestApps.Core;
using CrestApps.Core.AI.Mcp;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.OrchardCore.AI.Core.Drivers;
using CrestApps.OrchardCore.AI.Mcp.ViewModels;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Mcp.Drivers;

internal sealed class SseMcpConnectionDisplayDriver : ConnectionAuthDisplayDriverBase<McpConnection>
{
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<SseMcpConnectionDisplayDriver>("Connection");
    private static readonly LocalizationSource _authenticationSource = LocalizationSource.Create<SseMcpConnectionDisplayDriver>("Authentication");

    /// <summary>
    /// Initializes a new instance of the <see cref="SseMcpConnectionDisplayDriver"/> class.
    /// </summary>
    /// <param name="serviceProvider">The tenant's services, which hold the Secrets module when it is enabled.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SseMcpConnectionDisplayDriver(
        IServiceProvider serviceProvider,
        IStringLocalizer<SseMcpConnectionDisplayDriver> stringLocalizer)
        : base(serviceProvider, McpConstants.DataProtectionPurpose, stringLocalizer)
    {
    }

    public override IDisplayResult Edit(McpConnection connection, BuildEditorContext context)
    {
        if (connection.Source != McpConstants.TransportTypes.Sse)
        {
            return null;
        }

        return Combine(
            Initialize<SseConnectionFieldsViewModel>("SseMcpConnectionEndpoint_Edit", model => Populate(connection, model))
                .Location(l => l.Zone("Content", "1").Card(_connectionSource, "20")),
            Initialize<SseConnectionFieldsViewModel>("SseMcpConnectionAuthentication_Edit", model => Populate(connection, model))
                .Location(l => l.Zone("Content", "2").Card(_authenticationSource, "30")));
    }

    private static void Populate(McpConnection connection, SseConnectionFieldsViewModel model)
    {
        var metadata = connection.GetOrCreate<SseMcpConnectionMetadata>();
        model.Endpoint = metadata.Endpoint?.ToString();

        PopulateAuthFields(connection, metadata, model, McpJOptions.SchemaSerializerOptions);
    }

    public override async Task<IDisplayResult> UpdateAsync(McpConnection connection, UpdateEditorContext context)
    {
        if (connection.Source != McpConstants.TransportTypes.Sse)
        {
            return null;
        }

        var model = new SseConnectionFieldsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        Uri endpoint = null;

        if (string.IsNullOrEmpty(model.Endpoint))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["Endpoint field is required."]);
        }
        else if (!Uri.TryCreate(model.Endpoint, UriKind.Absolute, out endpoint))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["Invalid endpoint value."]);
        }
        else if (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["The endpoint must be a valid HTTP or HTTPS URL."]);
        }
        else if (!IsAllowedEndpoint(model.Endpoint))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endpoint), S["This address is on the site's own network. Use a public address, or ask the host to allow a private network for AI connections."]);
        }

        var metadata = connection.GetOrCreate<SseMcpConnectionMetadata>();
        var currentAddress = metadata.Endpoint?.ToString();

        if (await ApplyAuthFieldsAsync(context, model, connection, metadata, currentAddress, endpoint?.ToString()))
        {
            metadata.Endpoint = endpoint;
            connection.Put(metadata);

            if (!CredentialDestination.IsSameServer(currentAddress, endpoint?.ToString()))
            {
                // The tools were accepted from the previous server; those of the new one have to be reviewed.
                connection.Properties.Remove(nameof(McpConnectionToolPins));
            }
        }

        return Edit(connection, context);
    }
}
