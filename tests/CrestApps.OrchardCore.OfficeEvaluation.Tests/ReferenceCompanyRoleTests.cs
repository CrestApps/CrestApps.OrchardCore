using System.Text.Json.Nodes;
using CrestApps.OrchardCore.OfficeEvaluation.Running;
using CrestApps.OrchardCore.Testing;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

/// <summary>
/// The roles of the reference company. A permission whose name is wrong grants nothing and nobody is told, so its people
/// would silently be unable to do their work.
/// </summary>
public sealed class ReferenceCompanyRoleTests : IClassFixture<OfficeSiteFixture>
{
    private readonly OfficeSite _site;

    public ReferenceCompanyRoleTests(OfficeSiteFixture fixture)
    {
        Assert.SkipWhen(TestDatabase.IsSqlServer, "A task starts from a snapshot, which needs SQLite.");

        _site = fixture.Site;
    }

    [Fact]
    public async Task EveryContentTypePermissionOfARole_IsOneTheSiteKnows()
    {
        // Arrange
        var roles = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "reference-company", "default", "roles.json"), TestContext.Current.CancellationToken)).AsArray();

        // Act
        var known = await _site.Host.InTenantAsync(OfficeSite.Tenant, async services =>
        {
            var names = new HashSet<string>(StringComparer.Ordinal);

            foreach (var provider in services.GetServices<IPermissionProvider>())
            {
                names.UnionWith((await provider.GetPermissionsAsync()).Select(permission => permission.Name));
            }

            return names;
        });
        var unknown = roles
            .SelectMany(role => role["permissions"].AsArray().Select(permission => (Role: role["name"].GetValue<string>(), Permission: permission.GetValue<string>())))
            .Where(entry => entry.Permission.Contains('_', StringComparison.Ordinal) && !known.Contains(entry.Permission))
            .Select(entry => $"{entry.Role}: {entry.Permission}");

        // Assert: the other permissions may belong to a feature that the company turns on later, such as MCP.
        Assert.Empty(unknown);
    }
}
