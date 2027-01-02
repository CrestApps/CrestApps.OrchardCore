using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.ContentTransfer.Migrations;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentTransfer;

/// <summary>
/// Registers the Import Ledger feature.
/// </summary>
[Feature(ImportLedgerConstants.Feature)]
public sealed class ImportLedgerStartup : StartupBase
{
    private readonly IShellConfiguration _configuration;

    /// <summary>
    /// Initializes a new instance of the <see cref="ImportLedgerStartup"/> class.
    /// </summary>
    /// <param name="configuration">The site's configuration.</param>
    public ImportLedgerStartup(IShellConfiguration configuration)
    {
        _configuration = configuration;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<ImportLedgerOptions>(_configuration.GetSection(ImportLedgerConstants.ConfigurationSection));
        services.AddDataMigration<ImportLedgerMigrations>();
        services.AddImportLedger();
    }
}
