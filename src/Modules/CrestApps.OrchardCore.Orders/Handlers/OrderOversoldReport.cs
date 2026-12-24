using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Orders.Handlers;

/// <summary>
/// Whether an oversold report was saved with its sale. Deferred work runs when the request ends even when the
/// checkout rolled the completion back to retry it, so what tells staff checks the order as saved first: a rolled-back
/// completion tells nobody, and its retry, which reports again with a new time, tells them once.
/// </summary>
internal static class OrderOversoldReport
{
    public static async Task<bool> WasSavedAsync(IServiceProvider services, string orderId, DateTime? reportedUtc)
    {
        if (reportedUtc is null)
        {
            return false;
        }

        var order = await services.GetRequiredService<IOrderStore>().FindByIdAsync(orderId);

        return order?.OversoldUtc == reportedUtc;
    }
}
