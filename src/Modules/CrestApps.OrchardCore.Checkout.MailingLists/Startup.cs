using CrestApps.OrchardCore.Checkout.MailingLists.Drivers;
using CrestApps.OrchardCore.Checkout.MailingLists.Migrations;
using CrestApps.OrchardCore.Checkout.MailingLists.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.MailingLists.Models;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Checkout.MailingLists;

/// <summary>
/// Registers the welcome coupon of mailing lists: its card on the list editor, the member observer that issues the
/// codes, and the migration that makes the tenant's hash key the codes' idempotency keys are made with.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddKeyedHasher();
        services.AddDisplayDriver<MailingList, MailingListWelcomeCouponDisplayDriver>();
        services.AddMailingListMemberObserver<MailingListWelcomeCouponObserver>();
        services.AddDataMigration<WelcomeCouponMigrations>();
    }
}
