using CrestApps.OrchardCore.AccountingSync.Core.Providers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AccountingSync.QuickBooksOnline;

public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAccountingApiClient(QuickBooksOnlineAccountingProvider.HttpClientName);
        services.AddAccountingProvider<QuickBooksOnlineAccountingProvider>();
    }
}
