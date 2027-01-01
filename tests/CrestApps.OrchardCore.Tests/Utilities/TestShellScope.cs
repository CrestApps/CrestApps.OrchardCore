using Microsoft.Extensions.DependencyInjection;
using Moq;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Tests.Utilities;

/// <summary>
/// Runs code in a tenant's shell scope, with child scopes that get services of their own, as a request does.
/// </summary>
internal static class TestShellScope
{
    /// <summary>
    /// Runs the action in a scope of the services. A child scope it opens resolves the scoped ones again.
    /// </summary>
    /// <param name="services">The services of the tenant.</param>
    /// <param name="action">What to run, with the services of the outer scope.</param>
    public static async Task RunAsync(IServiceCollection services, Func<IServiceProvider, Task> action)
    {
        var shellHost = new Mock<IShellHost>();

        await using var provider = services
            .AddLogging()
            .AddSingleton(shellHost.Object)
            .AddSingleton(new ShellSettings { Name = "Default" })
            .BuildServiceProvider();

        ShellScope CreateScope() => new(new ShellContext
        {
            Settings = provider.GetRequiredService<ShellSettings>(),
            ServiceProvider = provider,
            IsActivated = true,
        });

        shellHost.Setup(host => host.GetScopeAsync(It.IsAny<ShellSettings>())).ReturnsAsync(CreateScope);

        await CreateScope().UsingServiceScopeAsync(scope => action(scope.ServiceProvider));
    }
}
