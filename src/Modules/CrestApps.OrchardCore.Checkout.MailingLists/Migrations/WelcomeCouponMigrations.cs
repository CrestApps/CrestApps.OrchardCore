using CrestApps.OrchardCore.SensitiveData;
using OrchardCore.Data.Migration;

namespace CrestApps.OrchardCore.Checkout.MailingLists.Migrations;

/// <summary>
/// Makes the tenant's hash key when the feature is turned on, so the key the welcome coupons' idempotency keys are made
/// with is never first made in a busy sign-up.
/// </summary>
internal sealed class WelcomeCouponMigrations : DataMigration
{
    private readonly IKeyedHasher _hasher;

    public WelcomeCouponMigrations(IKeyedHasher hasher)
    {
        _hasher = hasher;
    }

    public async Task<int> CreateAsync()
    {
        await _hasher.EnsureKeyAsync();

        return 1;
    }
}
