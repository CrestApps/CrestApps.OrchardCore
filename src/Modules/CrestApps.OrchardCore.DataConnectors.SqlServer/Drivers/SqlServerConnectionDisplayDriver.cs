using CrestApps.Core;
using CrestApps.OrchardCore.DataConnectors.Models;
using CrestApps.OrchardCore.DataConnectors.Services;
using CrestApps.OrchardCore.DataConnectors.SqlServer.ViewModels;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Environment.Shell;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.DataConnectors.SqlServer.Drivers;

/// <summary>
/// Edits the server, database and sign-in of a SQL Server connection. The password is write-only: an empty box keeps
/// the stored one.
/// </summary>
internal sealed class SqlServerConnectionDisplayDriver : DisplayDriver<DataConnection>
{
    private static readonly LocalizationSource _connectionSource = LocalizationSource.Create<SqlServerConnectionDisplayDriver>("Connection");
    private static readonly LocalizationSource _authenticationSource = LocalizationSource.Create<SqlServerConnectionDisplayDriver>("Authentication");

    private readonly IDataConnectorManager _connectorManager;
    private readonly IDataConnectionSecretManager _secretManager;
    private readonly bool _allowHostIdentity;

    internal readonly IStringLocalizer S;

    public SqlServerConnectionDisplayDriver(
        IDataConnectorManager connectorManager,
        IDataConnectionSecretManager secretManager,
        ShellSettings shellSettings,
        IOptions<SqlServerHostIdentityOptions> hostIdentityOptions,
        IStringLocalizer<SqlServerConnectionDisplayDriver> stringLocalizer)
    {
        _connectorManager = connectorManager;
        _secretManager = secretManager;
        _allowHostIdentity = SqlServerHostIdentity.IsAllowed(shellSettings, hostIdentityOptions.Value);
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(DataConnection connection, BuildEditorContext context)
    {
        if (!Applies(connection))
        {
            return null;
        }

        return Combine(
            Initialize<SqlServerConnectionViewModel>("SqlServerConnection_Edit", model => FillValues(model, connection))
                .Location(l => l.Zone("Content", "5").Card(_connectionSource, "20")),
            Initialize<SqlServerConnectionViewModel>("SqlServerConnectionAuthentication_Edit", model => FillValues(model, connection))
                .Location(l => l.Zone("Content", "6").Card(_authenticationSource, "30")));
    }

    private void FillValues(SqlServerConnectionViewModel model, DataConnection connection)
    {
            var settings = connection.GetOrCreate<SqlServerConnectionSettings>();

            model.Server = settings.Server;
            model.Database = settings.Database;
            model.Authentication = settings.Authentication;
            model.UserName = settings.UserName;
            model.Encrypt = settings.Encrypt;
            model.TrustServerCertificate = settings.TrustServerCertificate;
            model.ReadOnlyIntent = settings.ReadOnlyIntent;
            model.ConnectTimeoutSeconds = settings.ConnectTimeoutSeconds;
            model.Password = _secretManager.GetStored(connection, SqlServerDataConnector.PasswordSecret).ToInput();
            model.HasPassword = _secretManager.Has(connection, SqlServerDataConnector.PasswordSecret);
            model.AllowHostIdentity = _allowHostIdentity;
    }

    public override async Task<IDisplayResult> UpdateAsync(DataConnection connection, UpdateEditorContext context)
    {
        if (!Applies(connection))
        {
            return null;
        }

        var model = new SqlServerConnectionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        if (string.IsNullOrWhiteSpace(model.Server))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Server), S["The server is required."]);
        }
        else if (model.Server.Contains(';', StringComparison.Ordinal) || model.Server.Contains('=', StringComparison.Ordinal))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Server), S["Enter the server's name only, such as sql.example.com,1433, not a connection string."]);
        }

        if (string.IsNullOrWhiteSpace(model.Database))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Database), S["The database is required."]);
        }

        if (model.Authentication is SqlServerAuthenticationType.SqlLogin or SqlServerAuthenticationType.EntraServicePrincipal && string.IsNullOrWhiteSpace(model.UserName))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.UserName), S["The login or client ID is required."]);
        }

        if (!_allowHostIdentity && SqlServerHostIdentity.IsHostIdentity(model.Authentication))
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Authentication), S["Signing in as the site's host is only available on the default tenant."]);
        }

        if (model.ConnectTimeoutSeconds is < 1 or > 300)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.ConnectTimeoutSeconds), S["The connect timeout must be between 1 and 300 seconds."]);
        }

        var before = DataConnectionSecretDestinations.Get(_connectorManager, connection);

        connection.Put(new SqlServerConnectionSettings
        {
            Server = model.Server?.Trim(),
            Database = model.Database?.Trim(),
            Authentication = model.Authentication,
            UserName = model.UserName?.Trim(),
            Encrypt = model.Encrypt,
            TrustServerCertificate = model.TrustServerCertificate,
            ReadOnlyIntent = model.ReadOnlyIntent,
            ConnectTimeoutSeconds = model.ConnectTimeoutSeconds,
        });

        // The editor never shows the stored password, so whoever changes the server may not know it. It isn't sent to a new
        // one, nor over a connection that protects it less, and a client secret for Microsoft Entra isn't sent to the server as a password.
        var removed = DataConnectionSecretDestinations.RemoveMoved(_secretManager, connection, before, DataConnectionSecretDestinations.Get(_connectorManager, connection));

        // The password is only on screen for the ways to sign in that use it.
        if (model.Authentication is SqlServerAuthenticationType.SqlLogin or SqlServerAuthenticationType.EntraServicePrincipal)
        {
            var field = $"{Prefix}.{nameof(model.Password)}";

            await _secretManager.ApplyAsync(connection, SqlServerDataConnector.PasswordSecret, model.Password, context.Updater.ModelState, field, trim: false);

            if (!_secretManager.Has(connection, SqlServerDataConnector.PasswordSecret) && context.Updater.ModelState.GetFieldValidationState(field) != ModelValidationState.Invalid)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Password), removed.Count > 0
                    ? S["The server or the way of signing in changed, or the connection is less protected than before, so enter this credential again. The saved one is only sent where, and as protected as, it was entered for."]
                    : S["The password or client secret is required."]);
            }
        }

        return Edit(connection, context);
    }

    private static bool Applies(DataConnection connection)
        => string.Equals(connection.Connector, SqlServerDataConnector.Name, StringComparison.OrdinalIgnoreCase);
}
