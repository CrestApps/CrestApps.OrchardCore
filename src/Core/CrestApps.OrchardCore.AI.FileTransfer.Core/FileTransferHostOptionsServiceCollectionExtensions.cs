using CrestApps.Core.AI.FileSources.FileTransfer;
using CrestApps.Core.AI.Ftp;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Configuration;

namespace CrestApps.OrchardCore.AI.FileTransfer.Core;

/// <summary>
/// Registers <see cref="FileTransferHostOptions"/>.
/// </summary>
public static class FileTransferHostOptionsServiceCollectionExtensions
{
    /// <summary>
    /// Binds <see cref="FileTransferHostOptions"/> to the tenant's configuration, and CrestApps.Core's
    /// <see cref="FtpOptions"/>, which its FTP client checks each connection against, to the same settings, and registers
    /// the <see cref="FileTransferEgressPolicy"/> that reads them, also as the policy the package asks before it connects.
    /// Safe to call more than once.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddFileTransferHostOptions(this IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Transient<IConfigureOptions<FileTransferHostOptions>, FileTransferHostOptionsConfiguration>());
        services.TryAddEnumerable(ServiceDescriptor.Transient<IConfigureOptions<FtpOptions>, FtpOptionsConfiguration>());
        services.TryAddSingleton<FileTransferEgressPolicy>();

        // The package's default resolves a name and refuses nothing. A policy the host's operator registered is kept.
        foreach (var allowAll in services.Where(descriptor => descriptor.ImplementationType == typeof(DefaultRemoteFileEgressPolicy)).ToList())
        {
            services.Remove(allowAll);
        }

        services.TryAddSingleton<IRemoteFileEgressPolicy>(serviceProvider => serviceProvider.GetRequiredService<FileTransferEgressPolicy>());

        return services;
    }

    private sealed class FileTransferHostOptionsConfiguration : IConfigureOptions<FileTransferHostOptions>
    {
        private readonly IShellConfiguration _shellConfiguration;

        public FileTransferHostOptionsConfiguration(IShellConfiguration shellConfiguration)
        {
            _shellConfiguration = shellConfiguration;
        }

        public void Configure(FileTransferHostOptions options)
            => _shellConfiguration.GetSection(FileTransferHostOptions.SectionName).Bind(options);
    }

    // The editor refuses what the host doesn't allow, and the package refuses it again when it connects, so both read the
    // same settings.
    private sealed class FtpOptionsConfiguration : IConfigureOptions<FtpOptions>
    {
        private readonly IOptions<FileTransferHostOptions> _hostOptions;

        public FtpOptionsConfiguration(IOptions<FileTransferHostOptions> hostOptions)
        {
            _hostOptions = hostOptions;
        }

        public void Configure(FtpOptions options)
        {
            options.AllowAnyCertificate = _hostOptions.Value.AllowAnyFtpCertificate;
            options.AllowUnencrypted = _hostOptions.Value.AllowUnencryptedFtp;
        }
    }
}
