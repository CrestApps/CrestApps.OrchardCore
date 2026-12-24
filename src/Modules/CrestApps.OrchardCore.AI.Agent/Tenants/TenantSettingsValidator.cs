using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Configuration;

namespace CrestApps.OrchardCore.AI.Agent.Tenants;

/// <summary>
/// Checks the settings of a tenant as the Tenants admin page does. The validator of that page, ITenantValidator, is part
/// of the Orchard Core Tenants module, which this module cannot reference, so its rules are repeated here.
/// </summary>
internal static partial class TenantSettingsValidator
{
    /// <summary>
    /// Uses the database that the configuration of the application sets for every tenant, as the Tenants admin page does.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="input">The settings of the tenant, which are changed.</param>
    /// <param name="defaults">The default settings of a tenant, from the configuration.</param>
    public static void ApplyConfiguredDatabase(IServiceProvider services, TenantSettingsInput input, ShellSettings defaults)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(defaults);

        var provider = FindProvider(services, defaults["DatabaseProvider"]);

        if (provider is null)
        {
            return;
        }

        input.DatabaseProvider = provider.Value;

        if (!provider.HasConnectionString || !string.IsNullOrWhiteSpace(defaults["ConnectionString"]))
        {
            input.ConnectionString = defaults["ConnectionString"];
            input.Schema = defaults["Schema"];
        }
    }

    /// <summary>
    /// Checks the name, the address and the database settings of a tenant.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="input">The settings to check.</param>
    /// <param name="existing">The tenant that gets the settings, or <see langword="null"/> for a new tenant.</param>
    /// <returns>What is wrong with the settings; empty when nothing is.</returns>
    public static List<string> Validate(IServiceProvider services, TenantSettingsInput input, ShellSettings existing)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(input);

        var errors = new List<string>();
        var shellHost = services.GetRequiredService<IShellHost>();

        if (existing is null)
        {
            if (string.IsNullOrEmpty(input.Name) || !TenantNameRegex().IsMatch(input.Name))
            {
                errors.Add("The tenant name is invalid. It can hold letters, digits and underscores only, and no spaces.");
            }
            else if (shellHost.TryGetSettings(input.Name, out _))
            {
                errors.Add("A tenant with the same name already exists.");
            }
        }

        if (string.IsNullOrEmpty(input.RequestUrlPrefix) && string.IsNullOrEmpty(input.RequestUrlHost))
        {
            errors.Add("The requestUrlHost or requestUrlPrefix argument must be provided.");
        }

        if (input.RequestUrlPrefix?.Contains('/') == true)
        {
            errors.Add("The URL prefix cannot contain more than one segment, and no slash.");
        }

        // Two tenants with the same address would send the visitors of one to the other.
        if (shellHost.GetAllSettings().Any(settings =>
            !string.Equals(settings.Name, existing?.Name, StringComparison.OrdinalIgnoreCase) &&
            settings.HasUrlPrefix(input.RequestUrlPrefix) &&
            settings.HasUrlHost(input.RequestUrlHost)))
        {
            errors.Add("A tenant with the same host and prefix already exists.");
        }

        ValidateDatabase(services, input, errors);

        return errors;
    }

    /// <summary>
    /// Checks that the database of a new tenant can be reached and is not used by another tenant. A connection string that
    /// is missing is not an error: the person who sets up the tenant can give it.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="input">The settings to check.</param>
    /// <param name="settings">The settings of the new tenant.</param>
    /// <returns>What is wrong with the database, or <see langword="null"/>.</returns>
    public static async Task<string> ValidateConnectionAsync(IServiceProvider services, TenantSettingsInput input, ShellSettings settings)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(settings);

        var provider = FindProvider(services, input.DatabaseProvider);

        if (provider is { HasConnectionString: true } && string.IsNullOrWhiteSpace(input.ConnectionString))
        {
            return null;
        }

        var result = await services.GetRequiredService<IDbConnectionValidator>().ValidateAsync(new DbConnectionValidatorContext(settings, input));

        return result switch
        {
            DbConnectionValidatorResult.UnsupportedProvider => "The database provider is not supported.",
            DbConnectionValidatorResult.InvalidConnection => "The connection string is invalid or the server is unreachable.",
            DbConnectionValidatorResult.InvalidCertificate => "The security certificate of the database server is not trusted.",
            DbConnectionValidatorResult.DocumentTableFound => "The database, table prefix and schema are already in use.",
            _ => null,
        };
    }

    /// <summary>
    /// Finds a database provider by its value.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="value">The value, such as SqlConnection.</param>
    /// <returns>The provider, or <see langword="null"/> when there is none.</returns>
    public static DatabaseProvider FindProvider(IServiceProvider services, string value)
    {
        ArgumentNullException.ThrowIfNull(services);

        return string.IsNullOrEmpty(value)
            ? null
            : services.GetServices<DatabaseProvider>().FirstOrDefault(provider => string.Equals(provider.Value, value, StringComparison.Ordinal));
    }

    private static void ValidateDatabase(IServiceProvider services, TenantSettingsInput input, List<string> errors)
    {
        var provider = FindProvider(services, input.DatabaseProvider);

        if (provider is null)
        {
            errors.Add($"The database provider is not supported. Use one of these: {string.Join(", ", services.GetServices<DatabaseProvider>().Select(known => known.Value))}.");
        }

        // The options of the Tenants module are read from its configuration, for the same reason as its validator is not used.
        var options = services.GetRequiredService<IShellConfiguration>().GetSectionCompat("Tenants", "OrchardCore_Tenants");

        if (!string.IsNullOrWhiteSpace(options["TablePrefixPattern"]) || !string.IsNullOrWhiteSpace(options["SchemaPattern"]))
        {
            errors.Add("This site makes the table prefix or the schema of a tenant from a pattern, which this tool cannot do. Use the Tenants admin page.");
        }

        if (provider?.HasTablePrefix == true)
        {
            if (string.IsNullOrWhiteSpace(input.TablePrefix))
            {
                if (options.GetValue<bool>("RequireTablePrefix"))
                {
                    errors.Add("A table prefix is required.");
                }
            }
            else if (!SqlIdentifierRegex().IsMatch(input.TablePrefix))
            {
                errors.Add("The table prefix can hold letters, digits and underscores only, and must start with a letter or an underscore.");
            }
        }

        if (!string.IsNullOrWhiteSpace(input.Schema) && !SqlIdentifierRegex().IsMatch(input.Schema))
        {
            errors.Add("The schema can hold letters, digits and underscores only, and must start with a letter or an underscore.");
        }
    }

    [GeneratedRegex(@"^\w+\z")]
    private static partial Regex TenantNameRegex();

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*\z")]
    private static partial Regex SqlIdentifierRegex();
}
