using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Features.Authentication;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.AgenticCommerce.AI;

/// <summary>
/// The base of the store's commerce AI tools.
/// </summary>
public abstract class AgentCommerceToolBase : AIFunction
{
    /// <summary>
    /// The id of the store's own AI assistant, which its checkouts are kept under.
    /// </summary>
    public const string AssistantPlatformId = "site-assistant";

    /// <summary>
    /// The answer of the cart tools when they run outside the caller's own request, so there is no cart of theirs to use.
    /// </summary>
    protected const string NoVisitorMessage = "The cart can only be used by a visitor of the store's pages.";

    /// <summary>
    /// The JSON options the tools answer with.
    /// </summary>
    protected static readonly JsonSerializerOptions JsonOptions = JsonSerializerOptions.Web;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object> { ["Strict"] = false };

    /// <summary>
    /// Gets a value indicating whether the page the shopper has open runs the tool (WebMCP), so the request and its cookies
    /// are the shopper's browser's. The WebMCP endpoint sets the path, after it checked the page's antiforgery token; no
    /// argument or header does. A chat, an MCP client or a text provider only carries the shopper's words.
    /// </summary>
    protected static bool IsShoppersPage
        => AIToolCallPath.Current == AIToolCallPath.WebMcp;

    /// <summary>
    /// Returns the user id of the person who signed in, or <see langword="null"/> for a visitor. The caller is the one
    /// <see cref="AIToolCallerPrincipal"/> gives: a phone or SMS customer stays a visitor even when a staff member's request starts
    /// the turn, so the staff member is never taken for the buyer. Neither is a key or an application, such as an MCP client
    /// whose key acts as a role: it speaks for a shopper, and nobody can sign in as it to pay. The storefront tools run as a
    /// visitor, but the request of the shopper's own page (<see cref="IsShoppersPage"/>) is theirs, so the person signed in
    /// there is the buyer.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    protected static string GetCallerUserId(IServiceProvider services)
    {
        var caller = IsShoppersPage ? GetCallerRequest(services)?.User : AIToolCallerPrincipal.Get(services);

        return AIToolCallerPrincipal.GetCaller(caller).Trust == AIToolCallerTrust.User
            ? caller.FindFirstValue(ClaimTypes.NameIdentifier)
            : null;
    }

    /// <summary>
    /// Runs work for a shopper the way their own request would. Prices, price lists and what a product page shows are read
    /// from the request's user, so when that is somebody else (a key or an application an assistant signs in with, or the
    /// staff member whose request runs a phone customer's turn), the request is a visitor's while the work runs. A request
    /// of the shopper's own page (<see cref="IsShoppersPage"/>), or of the person the work is for, stays as it is.
    /// </summary>
    /// <remarks>
    /// The request's user changes for everything that reads it meanwhile. That is safe because a key or an application
    /// makes each call on a request of its own, and a staff member's request that runs a customer's turn runs nothing
    /// else. A chat hub, whose connection several calls share, signs in with the site's cookie only and runs no customer's
    /// turn for staff: its user is the shopper, so nothing changes there.
    /// </remarks>
    /// <typeparam name="T">The result type.</typeparam>
    /// <param name="services">The services of the tool call.</param>
    /// <param name="shopperId">The shopper's user id, from <see cref="GetCallerUserId"/>.</param>
    /// <param name="work">The work.</param>
    protected static async Task<T> RunForShopperAsync<T>(IServiceProvider services, string shopperId, Func<Task<T>> work)
    {
        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;
        var requestUser = httpContext?.User;

        if (requestUser?.Identity?.IsAuthenticated != true ||
            IsShoppersPage ||
            (shopperId is not null && string.Equals(requestUser.FindFirstValue(ClaimTypes.NameIdentifier), shopperId, StringComparison.Ordinal)))
        {
            return await work();
        }

        // Changed on the request's own feature, not on the context: the work can outlast a request the client dropped, and
        // the server uses the context again for another one.
        var authentication = httpContext.Features.GetRequiredFeature<IHttpAuthenticationFeature>();

        authentication.User = new ClaimsPrincipal(new ClaimsIdentity());

        try
        {
            return await work();
        }
        finally
        {
            authentication.User = requestUser;
        }
    }

    /// <summary>
    /// Returns the request whose cart the cart tools use, or <see langword="null"/> when there is no request or the tool's
    /// caller isn't the request's user (such as a phone customer whose turn a staff member's request started), so a cart
    /// is never someone else's. A WebMCP call is made by the page the shopper has open, so its request is always theirs,
    /// although the storefront tools run as a visitor. A request with a key or of an application (a site's own server key,
    /// the MCP server's key, a browser key, the A2A host's key) has no cart either: every caller of the key has the same
    /// user id, so they would all share one.
    /// </summary>
    /// <param name="services">The services of the tool call.</param>
    protected static HttpContext GetCallerRequest(IServiceProvider services)
    {
        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;

        return httpContext is not null &&
            !AIToolCallerPrincipal.IsApplication(httpContext.User) &&
            (IsShoppersPage || IsSameUser(AIToolCallerPrincipal.Get(services), httpContext.User))
            ? httpContext
            : null;
    }

    /// <summary>
    /// Returns whether the tool's caller and the request's user are the same person: the same principal, or both signed
    /// in as the same user. Two visitors are never taken for one: a phone or SMS customer whose turn a provider's webhook
    /// started is a visitor, and so is the webhook's request, whose cookies are the provider's.
    /// </summary>
    /// <param name="caller">The tool's caller.</param>
    /// <param name="requestUser">The request's user.</param>
    internal static bool IsSameUser(ClaimsPrincipal caller, ClaimsPrincipal requestUser)
    {
        if (caller is null)
        {
            return false;
        }

        if (ReferenceEquals(caller, requestUser))
        {
            return true;
        }

        if (caller.Identity?.IsAuthenticated != true || requestUser?.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        var userId = caller.FindFirstValue(ClaimTypes.NameIdentifier);

        return !string.IsNullOrEmpty(userId) &&
            string.Equals(userId, requestUser.FindFirstValue(ClaimTypes.NameIdentifier), StringComparison.Ordinal);
    }

    /// <summary>
    /// Returns a string argument, or <see langword="null"/>.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    protected static string Read(AIFunctionArguments arguments, string name)
    {
        if (arguments is null || !arguments.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        var text = value is JsonElement element ? (element.ValueKind == JsonValueKind.String ? element.GetString() : element.ToString()) : value.ToString();

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>
    /// Returns a JSON schema.
    /// </summary>
    /// <param name="schema">The schema's text.</param>
    protected static JsonElement Schema(string schema)
        => JsonSerializer.Deserialize<JsonElement>(schema);
}
