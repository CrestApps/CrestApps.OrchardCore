using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.OutboundRules.ContentTransfer;
using CrestApps.OrchardCore.OutboundRules.Core.Indexes;
using CrestApps.OrchardCore.OutboundRules.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Migrations;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PersonalData.Core;
using CrestApps.OrchardCore.YesSql.Core.Retention;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.OutboundRules;

/// <summary>
/// Lets the batch answers of the Reassigned Numbers Database be imported from a file through ContentTransfer.
/// </summary>
[RequireFeatures(ContentTransferConstants.Feature.ModuleId)]
public sealed class ContentTransferStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContentTransferImportTarget<ReassignedNumbersImportTarget>();
    }
}
