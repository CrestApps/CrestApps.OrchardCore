using CrestApps.Core;
using CrestApps.Core.AI.Ftp;
using CrestApps.Core.AI.Ftp.Models;
using CrestApps.Core.AI.Indexing;
using CrestApps.Core.AI.Mcp.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Sftp;
using CrestApps.Core.AI.Sftp.Models;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.FileTransfer.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CrestApps.OrchardCore.AI.FileTransfer.Core;

/// <summary>
/// Puts the <see cref="FileTransferEgressPolicy"/> on CrestApps.Core's FTP and SFTP connectors and MCP resource types when
/// a file source or a resource is saved through the catalog. When they connect, the package asks the same policy, which
/// <see cref="FileTransferHostOptionsServiceCollectionExtensions.AddFileTransferHostOptions"/> registers as its
/// <c>IRemoteFileEgressPolicy</c>: it connects only to the addresses the policy returns, never looks the name up again, and
/// keeps every passive FTP data connection on the address of the control connection.
/// </summary>
public static class FileTransferEgress
{
    /// <summary>
    /// The message shown when a server or proxy is on the site's own network.
    /// </summary>
    public const string RefusedMessage = "This server is on the site's own network, or its name could not be found. Use a public server, or ask the host to allow a private network for file transfers.";

    /// <summary>
    /// Guards the FTP ingestion connector. Call it after <c>AddCoreFtpIngestionConnector</c>.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddFtpIngestionEgressGuard(this IServiceCollection services)
        => services.AddFileTransferHostOptions()
            .DecorateKeyed<IIngestionConnector>(FtpIngestionConnector.ConnectorName, (serviceProvider, inner) => inner is EgressGuardedIngestionConnector
                ? inner
                : new EgressGuardedIngestionConnector(
                    inner,
                    serviceProvider.GetRequiredService<FileTransferEgressPolicy>(),
                    source => FtpHosts(source.GetOrCreate<FtpConnectionMetadata>())));

    /// <summary>
    /// Guards the SFTP ingestion connector. Call it after <c>AddCoreSftpIngestionConnector</c>.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddSftpIngestionEgressGuard(this IServiceCollection services)
        => services.AddFileTransferHostOptions()
            .DecorateKeyed<IIngestionConnector>(SftpIngestionConnector.ConnectorName, (serviceProvider, inner) => inner is EgressGuardedIngestionConnector
                ? inner
                : new EgressGuardedIngestionConnector(
                    inner,
                    serviceProvider.GetRequiredService<FileTransferEgressPolicy>(),
                    source => SftpHosts(source.GetOrCreate<SftpConnectionMetadata>())));

    /// <summary>
    /// Refuses an FTP or SFTP MCP resource on the site's own network when it is saved, and guards its connections.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddFileTransferResourceEgressGuard(this IServiceCollection services)
    {
        services.AddFileTransferHostOptions();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<McpResource>, FileTransferResourceEgressHandler>());

        return services;
    }

    /// <summary>
    /// The servers an FTP connection reaches.
    /// </summary>
    /// <param name="metadata">The connection.</param>
    public static IEnumerable<(string Field, string Host)> FtpHosts(FtpConnectionMetadata metadata)
    {
        if (!string.IsNullOrWhiteSpace(metadata?.Host))
        {
            yield return (nameof(FtpConnectionMetadata.Host), metadata.Host);
        }
    }

    /// <summary>
    /// The servers an SFTP connection reaches: the server, and the proxy when one is set.
    /// </summary>
    /// <param name="metadata">The connection.</param>
    public static IEnumerable<(string Field, string Host)> SftpHosts(SftpConnectionMetadata metadata)
    {
        if (!string.IsNullOrWhiteSpace(metadata?.Host))
        {
            yield return (nameof(SftpConnectionMetadata.Host), metadata.Host);
        }

        if (!string.IsNullOrWhiteSpace(metadata?.ProxyHost))
        {
            yield return (nameof(SftpConnectionMetadata.ProxyHost), metadata.ProxyHost);
        }
    }

    // Replaces a keyed registration with one that wraps what it resolved to.
    private static IServiceCollection DecorateKeyed<TService>(this IServiceCollection services, string key, Func<IServiceProvider, TService, TService> decorate)
        where TService : class
    {
        var descriptor = services.LastOrDefault(candidate => candidate.IsKeyedService && candidate.ServiceType == typeof(TService) && Equals(candidate.ServiceKey, key))
            ?? throw new InvalidOperationException($"No {typeof(TService).Name} is registered for '{key}'. Register the package's services first.");

        services.Remove(descriptor);
        services.Add(new ServiceDescriptor(typeof(TService), key, (serviceProvider, serviceKey) => decorate(serviceProvider, (TService)Resolve(descriptor, serviceProvider, serviceKey)), descriptor.Lifetime));

        return services;
    }

    private static object Resolve(ServiceDescriptor descriptor, IServiceProvider serviceProvider, object serviceKey)
        => descriptor.KeyedImplementationFactory?.Invoke(serviceProvider, serviceKey)
            ?? descriptor.KeyedImplementationInstance
            ?? ActivatorUtilities.CreateInstance(serviceProvider, descriptor.KeyedImplementationType);
}
