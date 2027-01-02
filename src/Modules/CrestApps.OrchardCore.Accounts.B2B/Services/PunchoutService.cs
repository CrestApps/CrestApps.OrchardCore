using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CrestApps.OrchardCore.Accounts.B2B.Models;
using CrestApps.OrchardCore.Carts.Core.Models;
using CrestApps.OrchardCore.Core.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using static CrestApps.OrchardCore.StringTruncation;

namespace CrestApps.OrchardCore.Accounts.B2B.Services;

/// <summary>
/// OCI punchout: an account's procurement system opens the store with the account's punchout key and the address to send
/// the cart back to (its HOOK_URL). The store signs in the account's punchout buyer; the buyer fills a cart and
/// transfers it back as OCI fields, and the order is placed in the procurement system.
/// </summary>
public sealed class PunchoutService
{
    public const string CookieName = "punchout";

    /// <summary>
    /// The claim a punchout session carries, with the account's id, so the session can be recognized and limited.
    /// </summary>
    public const string ClaimType = "punchout";

    // A key is 32 random bytes, as base64url.
    private const int KeyBytes = 32;

    private readonly IDataProtector _protector;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public PunchoutService(IDataProtectionProvider dataProtectionProvider, IHttpContextAccessor httpContextAccessor)
    {
        _protector = dataProtectionProvider.CreateProtector("CrestApps.B2BAccounts.Punchout");
        _httpContextAccessor = httpContextAccessor;
    }

    /// <summary>
    /// Makes a new punchout key: returns it, to show once, and the hash the account keeps.
    /// </summary>
    public static (string Key, string Hash) NewKey()
    {
        var key = SecretTokens.Create(KeyBytes);

        return (key, Hash(key));
    }

    // Upper-case hex, as the stored hashes already are.
    public static string Hash(string key)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key ?? string.Empty)));

    /// <summary>
    /// Returns whether a key is the account's punchout key.
    /// </summary>
    public static bool IsKey(B2BAccount account, string key)
        => account?.Punchout is { Enabled: true, KeyHash.Length: > 0 } punchout &&
            !string.IsNullOrEmpty(key) &&
            CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash(key)), Encoding.ASCII.GetBytes(punchout.KeyHash));

    /// <summary>
    /// Returns a HOOK_URL that can take the cart: an absolute https address, or http on the local machine.
    /// </summary>
    public static Uri ParseHookUrl(string value)
        => Uri.TryCreate(value?.Trim(), UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)) &&
            string.IsNullOrEmpty(uri.UserInfo)
                ? uri
                : null;

    /// <summary>
    /// Remembers the punchout for this browser: the account, the buyer it signed in, and where its cart goes back to.
    /// </summary>
    public void Start(string accountId, string userId, Uri hookUrl, string target)
    {
        var httpContext = _httpContextAccessor.HttpContext ?? throw new InvalidOperationException("A punchout starts in a request.");
        var payload = JsonSerializer.Serialize(new PunchoutSession(accountId, hookUrl.AbsoluteUri, SafeTarget(target), userId));

        httpContext.Response.Cookies.Append(CookieName, _protector.Protect(payload), new CookieOptions
        {
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.None,
            IsEssential = true,
            Path = string.IsNullOrEmpty(httpContext.Request.PathBase) ? "/" : httpContext.Request.PathBase.Value,
        });
    }

    /// <summary>
    /// Returns this browser's punchout, or <see langword="null"/>: only in the session the punchout signed in, as the buyer
    /// it signed in, carrying its <see cref="ClaimType"/> for the same account. A cookie left behind after signing out,
    /// after signing in as somebody else, or after the buyer signed in on their own (with a password, a code or a passkey)
    /// sends no cart to the procurement system (review 4).
    /// </summary>
    public PunchoutSession GetCurrent()
    {
        var httpContext = _httpContextAccessor.HttpContext;

        if (httpContext?.Request.Cookies[CookieName] is not { Length: > 0 } cookie ||
            httpContext.User?.Identity?.IsAuthenticated != true ||
            httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier) is not { Length: > 0 } userId)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<PunchoutSession>(_protector.Unprotect(cookie)) is { } session &&
                string.Equals(session.UserId, userId, StringComparison.Ordinal) &&
                !string.IsNullOrEmpty(session.AccountId) &&
                httpContext.User.HasClaim(ClaimType, session.AccountId)
                    ? session
                    : null;
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            return null;
        }
    }

    public void End()
        => _httpContextAccessor.HttpContext?.Response.Cookies.Delete(CookieName, new CookieOptions
        {
            Secure = true,
            SameSite = SameSiteMode.None,
            Path = string.IsNullOrEmpty(_httpContextAccessor.HttpContext.Request.PathBase) ? "/" : _httpContextAccessor.HttpContext.Request.PathBase.Value,
        });

    /// <summary>
    /// Returns the OCI fields for a cart, in order: each line's description, quantity, unit, price, currency, SKU and
    /// product id, numbered from 1.
    /// </summary>
    public static IReadOnlyList<KeyValuePair<string, string>> ToOciFields(CartPricing pricing)
    {
        ArgumentNullException.ThrowIfNull(pricing);

        var fields = new List<KeyValuePair<string, string>>();
        var number = 0;

        foreach (var line in pricing.Lines.Where(line => line.Problem is null && line.Line.Quantity > 0))
        {
            number++;

            var description = line.Title;

            // What one unit costs with its add-ons.
            var unitPrice = Math.Round(line.LineTotal / line.Line.Quantity, 4, MidpointRounding.AwayFromZero);

            Add(fields, "DESCRIPTION", number, Truncate(description, 40));
            Add(fields, "QUANTITY", number, line.Line.Quantity.ToString(CultureInfo.InvariantCulture));
            Add(fields, "UNIT", number, "EA");
            Add(fields, "PRICE", number, unitPrice.ToString("0.00##", CultureInfo.InvariantCulture));
            Add(fields, "PRICEUNIT", number, "1");
            Add(fields, "CURRENCY", number, pricing.Currency);
            Add(fields, "VENDORMAT", number, Truncate(line.Product?.Sku, 40));
            Add(fields, "EXT_PRODUCT_ID", number, line.Line.ContentItemId);

            if (description?.Length > 40)
            {
                fields.Add(new($"NEW_ITEM-LONGTEXT_{number}:132[]", description));
            }
        }

        return fields;
    }

    private static void Add(List<KeyValuePair<string, string>> fields, string name, int number, string value)
        => fields.Add(new($"NEW_ITEM-{name}[{number}]", value ?? string.Empty));

    // OCI names the frame to send the cart back to: _top, _parent or _self, never a script.
    private static string SafeTarget(string target)
        => target is "_top" or "_parent" or "_self" or "_blank" ? target : "_top";
}

/// <summary>
/// A browser's punchout: the account it's for, and where the cart goes back to.
/// </summary>
public sealed record PunchoutSession(string AccountId, string HookUrl, string Target, string UserId = null);
