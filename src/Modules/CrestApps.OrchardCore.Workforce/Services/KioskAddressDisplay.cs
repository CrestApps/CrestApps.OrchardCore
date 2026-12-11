using CrestApps.OrchardCore.Workforce.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;

namespace CrestApps.OrchardCore.Workforce.Services;

// A chat cannot deliver the kiosk credential. Let the same administrator collect it once on the
// kiosk editor. The current token hash also invalidates any pending display after another rotation.
internal sealed class KioskAddressDisplay(IDataProtectionProvider protection) : IDisposable
{
    private readonly MemoryCache _pending = new(new MemoryCacheOptions { SizeLimit = 256 });
    private readonly IDataProtector _protector = protection.CreateProtector(nameof(KioskAddressDisplay));
    private readonly Lock _gate = new();

    public void Store(string userId, TimeClockKiosk kiosk, string token)
    {
        lock (_gate)
        {
            _pending.Set((userId, kiosk.ItemId, kiosk.TokenHash), _protector.Protect(token),
                new MemoryCacheEntryOptions().SetSize(1).SetAbsoluteExpiration(TimeSpan.FromMinutes(5)));
        }
    }

    public string Take(string userId, TimeClockKiosk kiosk)
    {
        lock (_gate)
        {
            var key = (userId, kiosk.ItemId, kiosk.TokenHash);
            if (!_pending.TryGetValue<string>(key, out var value))
            {
                return null;
            }

            _pending.Remove(key);
            return _protector.Unprotect(value);
        }
    }

    public void Dispose() => _pending.Dispose();
}
