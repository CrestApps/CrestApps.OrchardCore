using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Tests.Core.Services;

/// <summary>
/// Two services that need each other take one of the two lazily (<c>AddLazy</c>).
/// </summary>
public sealed class LazyServiceCollectionExtensionsTests
{
    [Fact]
    public void AddLazy_LetsTwoServicesNeedEachOther()
    {
        // Arrange
        using var provider = new ServiceCollection()
            .AddScoped<Ping>()
            .AddScoped<Pong>()
            .AddLazy<Ping>()
            .AddLazy<Ping>()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var scope = provider.CreateScope();

        // Act
        var ping = scope.ServiceProvider.GetRequiredService<Ping>();

        // Assert: one of each per scope, and the second registration adds nothing.
        Assert.Same(ping, ping.Pong.Ping.Value);
        Assert.Single(scope.ServiceProvider.GetServices<Lazy<Ping>>());
    }

    private sealed class Ping
    {
        public Ping(Pong pong)
        {
            Pong = pong;
        }

        public Pong Pong { get; }
    }

    private sealed class Pong
    {
        public Pong(Lazy<Ping> ping)
        {
            Ping = ping;
        }

        public Lazy<Ping> Ping { get; }
    }
}
