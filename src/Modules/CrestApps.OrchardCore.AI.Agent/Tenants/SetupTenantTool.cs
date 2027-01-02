using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using Cysharp.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Abstractions.Setup;
using OrchardCore.Email;
using OrchardCore.Environment.Shell;
using OrchardCore.Modules;
using OrchardCore.Setup.Services;

namespace CrestApps.OrchardCore.AI.Agent.Tenants;

/// <summary>
/// Sets up a tenant that was created, with the checks of the Tenants admin page on its address and database.
/// </summary>
public sealed class SetupTenantTool : AIFunction
{
    public const string TheName = "setupTenant";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": {
          "type": "string",
          "description": "The name of the tenant to set up."
        },
        "username": {
          "type": "string",
          "description": "The username for the super user to setup the site with."
        },
        "email": {
          "type": "string",
          "description": "A valid email for the super user to setup the site with."
        },
        "password": {
          "type": "string",
          "description": "The password for the super user to setup the site with."
        },
        "title": {
          "type": "string",
          "description": "A title for the site."
        },
        "timeZoneId": {
          "type": "string",
          "description": "The Unix TimeZone id."
        },
        "databaseProvider": {
          "type": "string",
          "description": "The database provider to use instead of the tenant's own.",
          "enum": [
            "SqlConnection",
            "MySql",
            "Sqlite",
            "Postgres"
          ]
        },
        "requestUrlPrefix": {
          "type": "string",
          "description": "A URI prefix to use instead of the tenant's own: one segment without slashes. No other tenant can have the same host and prefix."
        },
        "requestUrlHost": {
          "type": "string",
          "description": "One or more qualified domain to use with this tenant instead of its own."
        },
        "connectionString": {
          "type": "string",
          "description": "The connection string to use when setting up the tenant."
        },
        "tablePrefix": {
          "type": "string",
          "description": "A SQL table prefix to use for every table."
        },
        "recipeName": {
          "type": "string",
          "description": "The name of the startup recipe to use during setup."
        }
      },
      "additionalProperties": false,
      "required": [
        "name",
        "username",
        "email",
        "password"
      ]
    }

    """);

    public override string Name => TheName;

    public override string Description => "Completes the setup of an uninitialized tenant, bringing the site online and making it available for incoming requests.";

    public override JsonElement JsonSchema => _jsonSchema;

    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        ArgumentNullException.ThrowIfNull(arguments.Services);

        var logger = arguments.Services.GetRequiredService<ILogger<SetupTenantTool>>();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' invoked.", Name);
        }

        var shellHost = arguments.Services.GetRequiredService<IShellHost>();
        var shellSettings = arguments.Services.GetRequiredService<ShellSettings>();
        var setupService = arguments.Services.GetRequiredService<ISetupService>();
        var identityOptions = arguments.Services.GetRequiredService<IOptions<IdentityOptions>>().Value;
        var emailAddressValidator = arguments.Services.GetRequiredService<IEmailAddressValidator>();
        var shellSettingsManager = arguments.Services.GetRequiredService<IShellSettingsManager>();
        var clock = arguments.Services.GetRequiredService<IClock>();

        if (!shellSettings.IsDefaultShell())
        {
            logger.LogWarning("AI tool '{ToolName}' failed: not supported outside the default tenant.", Name);

            return "This function is not supported in this tenant. It can only be used in the default tenant.";
        }

        if (!arguments.TryGetFirstString("name", out var name))
        {
            logger.LogWarning("AI tool '{ToolName}' failed: missing 'name' argument.", Name);

            return "Unable to find a name argument in the function arguments.";
        }

        if (!shellHost.TryGetSettings(name, out var tenantSettings))
        {
            logger.LogWarning("AI tool '{ToolName}' failed: tenant '{TenantName}' not found.", Name, name);

            return "Invalid tenant name provided.";
        }

        if (!arguments.TryGetFirstString("username", out var username))
        {
            logger.LogWarning("AI tool '{ToolName}' failed: missing 'username' argument.", Name);

            return "Unable to find a username argument in the function arguments.";
        }

        if (!arguments.TryGetFirstString("email", out var email))
        {
            logger.LogWarning("AI tool '{ToolName}' failed: missing 'email' argument.", Name);

            return "Unable to find a email argument in the function arguments.";
        }

        if (!arguments.TryGetFirstString("password", out var password))
        {
            logger.LogWarning("AI tool '{ToolName}' failed: missing 'password' argument.", Name);

            return "Unable to find a password argument in the function arguments.";
        }

        if (!tenantSettings.IsUninitialized())
        {
            logger.LogWarning("AI tool '{ToolName}' failed: tenant '{TenantName}' is already setup.", Name, name);

            return "The tenant is already setup.";
        }

        if (username.Any(c => !identityOptions.User.AllowedUserNameCharacters.Contains(c)))
        {
            logger.LogWarning("AI tool '{ToolName}' failed: username contains invalid characters for tenant '{TenantName}'.", Name, name);

            return $"The username contains not allowed characters. Allowed characters are: {string.Join(' ', identityOptions.User.AllowedUserNameCharacters)}";
        }

        if (!emailAddressValidator.Validate(email))
        {
            logger.LogWarning("AI tool '{ToolName}' failed: invalid email provided for tenant '{TenantName}'.", Name, name);

            return $"The email is invalid.";
        }

        var recipeName = arguments.GetFirstValueOrDefault("recipeName", tenantSettings["RecipeName"]);

        if (string.IsNullOrEmpty(recipeName))
        {
            logger.LogWarning("AI tool '{ToolName}' failed: missing 'recipeName' argument for tenant '{TenantName}'.", Name, name);

            return "The recipeName argument is required.";
        }

        var recipe = (await setupService.GetSetupRecipesAsync()).FirstOrDefault(x => x.Name == recipeName);

        if (recipe is null)
        {
            logger.LogWarning("AI tool '{ToolName}' failed: recipe '{RecipeName}' not found for tenant '{TenantName}'.", Name, recipeName, name);

            return "The recipe name is invalid.";
        }

        var input = TenantSettingsInput.Read(arguments, tenantSettings.Name, tenantSettings);

        using (var defaultSettings = shellSettingsManager.CreateDefaultSettings().AsDisposable())
        {
            TenantSettingsValidator.ApplyConfiguredDatabase(arguments.Services, input, defaultSettings);
        }

        if (string.IsNullOrEmpty(input.DatabaseProvider))
        {
            logger.LogWarning("AI tool '{ToolName}' failed: missing 'databaseProvider' argument for tenant '{TenantName}'.", Name, name);

            return "The databaseProvider argument is required.";
        }

        // The setup itself checks that the database can be reached and is not in use.
        var errors = TenantSettingsValidator.Validate(arguments.Services, input, tenantSettings);
        var provider = TenantSettingsValidator.FindProvider(arguments.Services, input.DatabaseProvider);

        if (provider?.HasConnectionString == true && string.IsNullOrWhiteSpace(input.ConnectionString))
        {
            errors.Add("The connection string is required for this database provider.");
        }

        if (errors.Count > 0)
        {
            logger.LogWarning("AI tool '{ToolName}' failed: the settings of tenant '{TenantName}' are not valid.", Name, name);

            return $"The tenant was not set up. {string.Join(' ', errors)}";
        }

        var timeZoneId = ResolveTimeZoneId(arguments, clock);

        // The settings the site keeps in memory are not changed: a setup that fails must leave the tenant as it was.
        var newSettings = new ShellSettings(tenantSettings)
        {
            RequestUrlHost = input.RequestUrlHost,
            RequestUrlPrefix = input.RequestUrlPrefix,
        };

        newSettings["RecipeName"] = recipe.Name;
        newSettings["Category"] = arguments.GetFirstValueOrDefault("category", tenantSettings["Category"]);
        newSettings["Description"] = arguments.GetFirstValueOrDefault("description", tenantSettings["Description"]);

        var setupContext = new SetupContext
        {
            ShellSettings = newSettings,
            EnabledFeatures = null, // default list.
            Errors = new Dictionary<string, string>(),
            Recipe = recipe,
            Properties = new Dictionary<string, object>
            {
                { SetupConstants.SiteName, arguments.GetFirstValueOrDefault("title", tenantSettings.Name) },
                { SetupConstants.AdminUsername, username },
                { SetupConstants.AdminEmail, email },
                { SetupConstants.AdminPassword, password },
                { SetupConstants.SiteTimeZone, timeZoneId },
                { SetupConstants.DatabaseProvider, input.DatabaseProvider },
                { SetupConstants.DatabaseConnectionString, provider.HasConnectionString ? input.ConnectionString : null },
                { SetupConstants.DatabaseTablePrefix, input.TablePrefix },
                { SetupConstants.DatabaseSchema, input.Schema },
            },
        };

        // Requests to the tenant wait while it is set up, as they do when its setup page is used.
        tenantSettings.AsInitializing();

        var completed = false;

        try
        {
            await setupService.SetupAsync(setupContext);

            completed = setupContext.Errors.Count == 0;
        }
        finally
        {
            if (!completed)
            {
                tenantSettings.AsUninitialized();
            }
        }

        // Check if any Setup component failed (e.g., database connection validation).
        if (setupContext.Errors.Count > 0)
        {
            logger.LogWarning("AI tool '{ToolName}' failed: setup of tenant '{TenantName}' encountered errors.", Name, name);

            using var builder = ZString.CreateStringBuilder();

            builder.Append("Failed to setup the tenant due to the following errors:");

            foreach (var error in setupContext.Errors)
            {
                builder.Append(error.Key);
                builder.Append(": ");
                builder.AppendLine(error.Value);
            }

            return builder.ToString();
        }

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", Name);
        }

        return $"The tenant {name} was setup successfully.";
    }

    // The time zone the arguments name, when the clock knows it; otherwise the system's.
    private static string ResolveTimeZoneId(AIFunctionArguments arguments, IClock clock)
    {
        string timeZoneId = null;

        if (arguments.TryGetFirstString("timeZoneId", out var id))
        {
            var zone = clock.GetTimeZones()
                .FirstOrDefault(x => x.TimeZoneId.Equals(id, StringComparison.OrdinalIgnoreCase));

            if (zone is not null)
            {
                timeZoneId = zone.TimeZoneId;
            }
        }

        return timeZoneId ?? clock.GetSystemTimeZone().TimeZoneId;
    }
}
