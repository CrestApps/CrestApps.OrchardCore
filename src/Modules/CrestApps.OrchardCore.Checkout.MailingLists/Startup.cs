using CrestApps.OrchardCore.Checkout.MailingLists.Drivers;
using CrestApps.OrchardCore.Checkout.MailingLists.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.MailingLists.Models;
using CrestApps.OrchardCore.MailingLists.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Checkout.MailingLists;

/// <summary>
/// Registers the welcome coupon of mailing lists: its card on the list editor, the member observer that issues the
/// codes, the checks of the card's settings, and CrestApps.Core's keyed hasher the codes' idempotency keys are made with.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddTenantRemoteAddressProtector();
        services.AddDisplayDriver<MailingList, MailingListWelcomeCouponDisplayDriver>();
        services.AddMailingListMemberObserver<MailingListWelcomeCouponObserver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IMailingListSettingsValidator, MailingListWelcomeCouponSettingsValidator>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IMailingListProfileFieldProvider, WelcomeCouponProfileFields>());
    }
}
