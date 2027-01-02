using System.Net;
using System.Net.Http.Json;

namespace CrestApps.OrchardCore.Commerce.IntegrationTests;

/// <summary>
/// What a buyer's browser does in a checkout.
/// </summary>
internal static class CheckoutBrowser
{
    /// <summary>
    /// Posts a form and returns where it redirects to.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <param name="form">The form.</param>
    public static async Task<Uri> PostAsync(HttpClient client, (string Action, List<KeyValuePair<string, string>> Fields) form)
    {
        using var content = new FormUrlEncodedContent(form.Fields);
        using var response = await client.PostAsync(form.Action, content, TestContext.Current.CancellationToken);

        Assert.True(response.StatusCode is HttpStatusCode.Redirect, $"{form.Action} answered {(int)response.StatusCode}.");

        return response.Headers.Location;
    }

    /// <summary>
    /// Posts what the script of a page posts, and expects it to be accepted.
    /// </summary>
    /// <param name="client">The browser.</param>
    /// <param name="path">The address.</param>
    /// <param name="body">What is posted.</param>
    public static async Task PostJsonAsync(HttpClient client, string path, object body)
    {
        using var response = await client.PostAsJsonAsync(path, body, TestContext.Current.CancellationToken);

        Assert.True(response.IsSuccessStatusCode, $"{path} answered {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)}");
    }

    /// <summary>
    /// Fills in a field of a form, whatever the prefix of its name.
    /// </summary>
    /// <param name="fields">The fields.</param>
    /// <param name="name">The name.</param>
    /// <param name="value">The value.</param>
    public static void Set(List<KeyValuePair<string, string>> fields, string name, string value)
    {
        var index = fields.FindIndex(field => field.Key.EndsWith('.' + name, StringComparison.Ordinal));

        Assert.True(index >= 0, $"The form has no field '{name}'.");

        fields[index] = new(fields[index].Key, value);
    }
}
