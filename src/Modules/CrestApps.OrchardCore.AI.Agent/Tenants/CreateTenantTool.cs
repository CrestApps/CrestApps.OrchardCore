using System.Text.Json;
using CrestApps.Core.AI.Extensions;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Data;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.AI.Agent.Tenants;

/// <summary>
/// Creates a tenant that still has to be set up, with the checks of the Tenants admin page.
/// </summary>
public sealed class CreateTenantTool : AIFunction
{
    public const string TheName = "createTenant";

    private static readonly JsonElement _jsonSchema = JsonSerializer.Deserialize<JsonElement>(
    """
    {
      "type": "object",
      "properties": {
        "name": {
          "type": "string",
          "description": "A unique name for the tenant to be used as identifier: letters, digits and underscores only."
        },
        "databaseProvider": {
          "type": "string",
          "description": "The database provider to use.",
          "enum": [
            "SqlConnection",
            "MySql",
            "Sqlite",
            "Postgres"
          ]
        },
        "requestUrlPrefix": {
          "type": "string",
          "description": "A URI prefix to use: one segment without slashes. No other tenant can have the same host and prefix."
        },
        "requestUrlHost": {
          "type": "string",
          "description": "One or more qualified domain to use with this tenant."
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
        "recipeName"
      ]
    }

    """);

    public override string Name => TheName;

    public override string Description => "Creates a new tenant or site in an uninitialized state, requiring setup before it becomes live and available.";

    public override JsonElement JsonSchema => _jsonSchema;

    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>()
    {
        ["Strict"] = false,
    };

    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        ArgumentNullException.ThrowIfNull(arguments.Services);

        var logger = arguments.Services.GetRequiredService<ILogger<CreateTenantTool>>();

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' invoked.", Name);
        }

        var shellHost = arguments.Services.GetRequiredService<IShellHost>();
        var shellSettings = arguments.Services.GetRequiredService<ShellSettings>();
        var shellSettingsManager = arguments.Services.GetRequiredService<IShellSettingsManager>();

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

        if (!arguments.TryGetFirstString("recipeName", out var recipeName))
        {
            logger.LogWarning("AI tool '{ToolName}' failed: missing 'recipeName' argument.", Name);

            return "Unable to find a recipeName argument in the function arguments.";
        }

        using var newShellSettings = shellSettingsManager
            .CreateDefaultSettings()
            .AsUninitialized()
            .AsDisposable();

        newShellSettings.Name = name;

        var input = TenantSettingsInput.Read(arguments, name, newShellSettings);

        TenantSettingsValidator.ApplyConfiguredDatabase(arguments.Services, input, newShellSettings);

        if (string.IsNullOrEmpty(input.DatabaseProvider))
        {
            input.DatabaseProvider = arguments.Services.GetServices<DatabaseProvider>().FirstOrDefault(provider => provider.IsDefault)?.Value;
        }

        var errors = TenantSettingsValidator.Validate(arguments.Services, input, existing: null);

        // The database is not contacted for settings that are refused anyway.
        if (errors.Count == 0 && await TenantSettingsValidator.ValidateConnectionAsync(arguments.Services, input, newShellSettings) is { } connectionError)
        {
            errors.Add(connectionError);
        }

        if (errors.Count > 0)
        {
            logger.LogWarning("AI tool '{ToolName}' failed: the settings of the new tenant are not valid.", Name);

            return $"The tenant was not created. {string.Join(' ', errors)}";
        }

        newShellSettings.RequestUrlHost = input.RequestUrlHost;
        newShellSettings.RequestUrlPrefix = input.RequestUrlPrefix;
        newShellSettings["DatabaseProvider"] = input.DatabaseProvider;
        newShellSettings["ConnectionString"] = input.ConnectionString;
        newShellSettings["TablePrefix"] = input.TablePrefix;
        newShellSettings["Schema"] = input.Schema;
        newShellSettings["RecipeName"] = recipeName;

        // Without a secret, anyone who opens the address of the tenant could set it up. The Tenants page puts it in its link.
        newShellSettings["Secret"] = Guid.NewGuid().ToString();

        if (arguments.TryGetFirstString("category", out var category))
        {
            newShellSettings["Category"] = category;
        }

        if (arguments.TryGetFirstString("description", out var description))
        {
            newShellSettings["Description"] = description;
        }

        await shellHost.UpdateShellSettingsAsync(newShellSettings);

        if (logger.IsEnabled(LogLevel.Debug))
        {
            logger.LogDebug("AI tool '{ToolName}' completed.", Name);
        }

        return $"The tenant {name} was created successfully.";
    }
}
