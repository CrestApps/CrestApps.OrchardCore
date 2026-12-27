using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Psa.IntegrationTests;

/// <summary>
/// Opens a tenant's admin pages as its administrator and posts their forms back the way a browser does: every field of
/// the form with its value as the page drew it (a checked box, the selected options of a list, a text area's text),
/// without the fields of a <c>&lt;template&gt;</c> (the repeaters' blank rows, which a browser never posts), with the
/// antiforgery cookie and token the page gave. The tenant must not require two-factor sign-in.
/// </summary>
internal sealed partial class PsaAdminSession : IDisposable
{
    private readonly HttpClientHandler _handler;
    private readonly HttpClient _client;
    private readonly string _prefix;

    private PsaAdminSession(HttpClientHandler handler, HttpClient client, string prefix)
    {
        _handler = handler;
        _client = client;
        _prefix = prefix;
    }

    /// <summary>
    /// Signs in as the tenant's administrator with a cookie made as the site makes it.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="tenant">The tenant.</param>
    /// <returns>The session.</returns>
    public static Task<PsaAdminSession> SignInAsync(PsaTestHost host, PsaTenant tenant)
        => SignInAsync(host, tenant, PsaTestHost.AdminUserName);

    /// <summary>
    /// Signs in as a user of the tenant with a cookie made as the site makes it.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="tenant">The tenant.</param>
    /// <param name="userName">The user's name.</param>
    /// <returns>The session.</returns>
    public static async Task<PsaAdminSession> SignInAsync(PsaTestHost host, PsaTenant tenant, string userName)
    {
        var settings = host.GetSettings(tenant.Name);
        var cookies = await host.InTenantAsync(tenant, async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName);
            var principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);
            var options = services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
            var now = DateTimeOffset.UtcNow;
            var value = options.TicketDataFormat.Protect(new AuthenticationTicket(principal, new AuthenticationProperties { IssuedUtc = now, ExpiresUtc = now.AddHours(1) }, IdentityConstants.ApplicationScheme));
            var context = new DefaultHttpContext();

            options.CookieManager.AppendResponseCookie(context, options.Cookie.Name, value, new CookieOptions());

            return context.Response.Headers.SetCookie.Select(header => header.Split(';', 2)[0]).ToList();
        });

        var handler = new HttpClientHandler { AllowAutoRedirect = false, UseCookies = true, CookieContainer = new CookieContainer() };

        foreach (var cookie in cookies)
        {
            var parts = cookie.Split('=', 2);
            handler.CookieContainer.Add(host.BaseAddress, new Cookie(parts[0], parts[1], "/"));
        }

        return new PsaAdminSession(handler, new HttpClient(handler) { BaseAddress = host.BaseAddress }, settings.RequestUrlPrefix);
    }

    /// <summary>
    /// Asks for a page.
    /// </summary>
    /// <param name="path">The path after the tenant's prefix, such as <c>Admin/agreements/edit/1</c>.</param>
    /// <returns>The answer's status code and body.</returns>
    public async Task<(HttpStatusCode Status, string Html)> GetAsync(string path)
    {
        using var response = await _client.GetAsync(Url(path), TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>
    /// Posts fields to a path.
    /// </summary>
    /// <param name="path">The path after the tenant's prefix, or an absolute path such as a form's action.</param>
    /// <param name="fields">The fields, in order.</param>
    /// <returns>The answer's status code, body and redirect target.</returns>
    public async Task<(HttpStatusCode Status, string Html, string Location)> PostAsync(string path, IEnumerable<KeyValuePair<string, string>> fields)
    {
        using var content = new FormUrlEncodedContent(fields);
        using var response = await _client.PostAsync(path.StartsWith('/') ? path : Url(path), content, TestContext.Current.CancellationToken);

        return (response.StatusCode, await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), response.Headers.Location?.ToString());
    }

    /// <summary>
    /// Reads the form of a page whose action contains a text, as a browser would post it.
    /// </summary>
    /// <param name="html">The page.</param>
    /// <param name="actionContains">
    /// A part of the form's action, such as <c>/agreements/edit/</c>, or <see langword="null"/> for the first form that
    /// posts to its own page, which has no action.
    /// </param>
    /// <returns>The form's action and its fields in document order.</returns>
    public static (string Action, List<KeyValuePair<string, string>> Fields) ReadForm(string html, string actionContains)
    {
        // A browser posts no field of a template, and runs no script here.
        var page = TemplateRegex().Replace(ScriptRegex().Replace(html, string.Empty), string.Empty);

        foreach (Match form in FormRegex().Matches(page))
        {
            var attributes = Attributes(form.Groups["tag"].Value);

            var hasAction = attributes.TryGetValue("action", out var action);
            var found = actionContains is null
                ? !hasAction && attributes.TryGetValue("method", out var method) && string.Equals(method, "post", StringComparison.OrdinalIgnoreCase)
                : hasAction && action.Contains(actionContains, StringComparison.OrdinalIgnoreCase);

            if (!found)
            {
                continue;
            }

            var fields = new List<KeyValuePair<string, string>>();

            foreach (Match field in FieldRegex().Matches(form.Groups["body"].Value))
            {
                var tag = Attributes(field.Groups["open"].Value);

                if (!tag.TryGetValue("name", out var name) || string.IsNullOrEmpty(name) || tag.ContainsKey("disabled"))
                {
                    continue;
                }

                switch (field.Groups["kind"].Value.ToLowerInvariant())
                {
                    case "input":
                        var type = tag.TryGetValue("type", out var kind) ? kind.ToLowerInvariant() : "text";

                        if (type is "submit" or "button" or "reset" or "file" or "image")
                        {
                            break;
                        }

                        if (type is "checkbox" or "radio" && !tag.ContainsKey("checked"))
                        {
                            break;
                        }

                        fields.Add(new(name, tag.TryGetValue("value", out var value) ? value : type is "checkbox" or "radio" ? "on" : string.Empty));

                        break;

                    case "textarea":
                        // A browser drops the line break that follows the opening tag.
                        var text = WebUtility.HtmlDecode(field.Groups["inner"].Value);
                        fields.Add(new(name, text.StartsWith("\r\n", StringComparison.Ordinal) ? text[2..] : text.StartsWith('\n') ? text[1..] : text));

                        break;

                    case "select":
                        var options = OptionRegex().Matches(field.Groups["inner"].Value)
                            .Select(option => (Attributes: Attributes(option.Groups["tag"].Value), Text: WebUtility.HtmlDecode(option.Groups["text"].Value).Trim()))
                            .Where(option => !option.Attributes.ContainsKey("disabled"))
                            .ToList();
                        var selected = options.Where(option => option.Attributes.ContainsKey("selected")).ToList();

                        if (selected.Count == 0 && !tag.ContainsKey("multiple") && options.Count > 0)
                        {
                            selected.Add(options[0]);
                        }

                        fields.AddRange(selected.Select(option => new KeyValuePair<string, string>(name, option.Attributes.TryGetValue("value", out var optionValue) ? optionValue : option.Text)));

                        break;
                }
            }

            return (action, fields);
        }

        throw new InvalidOperationException(actionContains is null
            ? "The page has no form that posts to itself."
            : $"The page has no form whose action contains '{actionContains}'.");
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _client.Dispose();
        _handler.Dispose();
    }

    private string Url(string path)
        => $"{_prefix}/{path}";

    private static Dictionary<string, string> Attributes(string tag)
    {
        var attributes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match attribute in AttributeRegex().Matches(tag))
        {
            var value = attribute.Groups["dq"].Success ? attribute.Groups["dq"].Value : attribute.Groups["sq"].Success ? attribute.Groups["sq"].Value : attribute.Groups["bare"].Value;
            attributes.TryAdd(attribute.Groups["name"].Value, WebUtility.HtmlDecode(value));
        }

        return attributes;
    }

    // A tag runs to the first ">" outside a quoted value: a value such as data-selected-text-format="count > 3" holds one.
    [GeneratedRegex(@"<script\b(?:[^>""']|""[^""]*""|'[^']*')*>.*?</script>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ScriptRegex();

    [GeneratedRegex(@"<template\b(?:[^>""']|""[^""]*""|'[^']*')*>.*?</template>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex TemplateRegex();

    [GeneratedRegex(@"(?<tag><form\b(?:[^>""']|""[^""]*""|'[^']*')*>)(?<body>.*?)</form>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex FormRegex();

    [GeneratedRegex(@"(?<open><(?<kind>input)\b(?:[^>""']|""[^""]*""|'[^']*')*>)|(?<open><(?<kind>textarea|select)\b(?:[^>""']|""[^""]*""|'[^']*')*>)(?<inner>.*?)</\k<kind>>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex FieldRegex();

    [GeneratedRegex(@"(?<tag><option\b(?:[^>""']|""[^""]*""|'[^']*')*>)(?<text>.*?)</option>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex OptionRegex();

    [GeneratedRegex(@"(?<name>[^\s=/>""']+)(?:\s*=\s*(?:""(?<dq>[^""]*)""|'(?<sq>[^']*)'|(?<bare>[^\s>]+)))?", RegexOptions.Singleline)]
    private static partial Regex AttributeRegex();
}
