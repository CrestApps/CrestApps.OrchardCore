using System.Net;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.SiteResources.IntegrationTests;

/// <summary>
/// The steps of the appearance customization pages the tests share: add a profile and publish it.
/// </summary>
internal static partial class ThemeProfilePages
{
    public const string List = "Admin/appearance-customizations";

    /// <summary>
    /// Adds a profile and returns the address of its page.
    /// </summary>
    public static async Task<string> AddProfileAsync(HttpClient admin, string name)
    {
        const string address = List + "/add-profile";
        using var form = new FormUrlEncodedContent(
        [
            new("__RequestVerificationToken", OrchardTestHost.AntiforgeryToken(await admin.GetStringAsync(address, TestContext.Current.CancellationToken))),
            new("Name", name),
        ]);
        using var added = await admin.PostAsync(address, form, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, added.StatusCode);

        var profile = ProfileAddressRegex().Match(added.Headers.Location.ToString());
        Assert.True(profile.Success, "Adding a profile doesn't open it.");

        return $"{List}/{profile.Groups["id"].Value}";
    }

    /// <summary>
    /// Confirms publishing a profile.
    /// </summary>
    public static async Task PublishAsync(HttpClient admin, string profile)
    {
        var (action, confirmation) = TestForm.Read(await admin.GetStringAsync(profile + "/publish", TestContext.Current.CancellationToken), "/publish");
        using var form = new FormUrlEncodedContent(confirmation);
        using var published = await admin.PostAsync(action, form, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, published.StatusCode);
    }

    [GeneratedRegex("/appearance-customizations/(?<id>[a-z0-9]{26})$", RegexOptions.IgnoreCase)]
    private static partial Regex ProfileAddressRegex();
}
