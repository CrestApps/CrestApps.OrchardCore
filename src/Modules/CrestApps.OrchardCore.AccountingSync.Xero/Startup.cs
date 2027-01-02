using CrestApps.OrchardCore.AccountingSync.Core.Providers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AccountingSync.Xero;

public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAccountingApiClient(XeroAccountingProvider.HttpClientName);
        services.AddAccountingProvider<XeroAccountingProvider>();
    }
}
