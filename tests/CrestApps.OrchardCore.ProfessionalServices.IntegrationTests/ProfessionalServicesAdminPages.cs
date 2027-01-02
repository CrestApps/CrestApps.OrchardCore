using System.Net;
using CrestApps.OrchardCore.Testing;

namespace CrestApps.OrchardCore.ProfessionalServices.IntegrationTests;

/// <summary>
/// Asks for admin pages of a tenant as its administrator, to prove they render.
/// </summary>
internal static class ProfessionalServicesAdminPages
{
    /// <summary>
    /// Signs in as the tenant's administrator and asks for admin pages, one after another.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="tenant">The tenant.</param>
    /// <param name="paths">The paths after the tenant's prefix, such as <c>Admin/ai/suggestions</c>.</param>
    /// <returns>The pages that did not answer 200, each with its status code; empty when all of them render.</returns>
    public static async Task<IReadOnlyList<string>> FindFailuresAsync(ProfessionalServicesTestHost host, TestTenant tenant, params string[] paths)
    {
        var failures = new List<string>();
        using var client = await host.CreateClientAsync(tenant);

        foreach (var path in paths)
        {
            using var response = await client.GetAsync(path, TestContext.Current.CancellationToken);

            if (response.StatusCode != HttpStatusCode.OK)
            {
                failures.Add($"{path}: {response.StatusCode}");
            }
        }

        return failures;
    }
}
