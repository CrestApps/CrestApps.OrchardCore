using CrestApps.OrchardCore.Users.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Applies the session policy's password and lockout rules to ASP.NET Core Identity, which Orchard Core leaves at
/// Identity's defaults. A field set to 0 keeps the default; lockout always applies to new users.
/// </summary>
internal sealed class SessionPolicyIdentityOptions : IConfigureOptions<IdentityOptions>
{
    private readonly ISiteService _siteService;

    public SessionPolicyIdentityOptions(ISiteService siteService)
    {
        _siteService = siteService;
    }

    public void Configure(IdentityOptions options)
    {
        var settings = _siteService.GetSettings<SessionPolicySettings>();

        Apply(settings, options);
    }

    internal static void Apply(SessionPolicySettings settings, IdentityOptions options)
    {
        if (settings.PasswordMinLength > 0)
        {
            options.Password.RequiredLength = Math.Max(settings.PasswordMinLength, options.Password.RequiredLength);
        }

        if (settings.PasswordMinUniqueChars > 0)
        {
            options.Password.RequiredUniqueChars = Math.Max(settings.PasswordMinUniqueChars, options.Password.RequiredUniqueChars);
        }

        if (settings.MaxFailedSignIns > 0)
        {
            options.Lockout.MaxFailedAccessAttempts = settings.MaxFailedSignIns;
        }

        if (settings.LockoutMinutes > 0)
        {
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(settings.LockoutMinutes);
        }

        options.Lockout.AllowedForNewUsers = true;
    }
}
