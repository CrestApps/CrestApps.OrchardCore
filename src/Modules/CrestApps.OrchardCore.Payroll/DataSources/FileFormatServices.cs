using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell.Scope;

namespace CrestApps.OrchardCore.Payroll.DataSources;

/// <summary>
/// The services of the request or background task a file is written in. A file format is one object for the whole site, so
/// it can't be given them when it is made.
/// </summary>
internal static class FileFormatServices
{
    /// <summary>
    /// Gets a service of the current shell scope.
    /// </summary>
    /// <typeparam name="T">The service.</typeparam>
    /// <returns>The service, or <see langword="null"/> without a scope or when the site has none.</returns>
    public static T Get<T>()
        where T : class
        => ShellScope.Current is null ? null : ShellScope.Services.GetService<T>();
}
