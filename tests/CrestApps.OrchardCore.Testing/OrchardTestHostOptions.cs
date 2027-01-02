using System.Reflection;
using CrestApps.OrchardCore.Testing.Simulation;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// How an <see cref="OrchardTestHost"/> is built.
/// </summary>
public sealed class OrchardTestHostOptions
{
    /// <summary>
    /// Gets or sets the assembly whose dependencies hold the modules the host loads, the test project's assembly. Defaults
    /// to the entry assembly, which is the test assembly under xunit v3.
    /// </summary>
    public Assembly ApplicationAssembly { get; set; }

    /// <summary>
    /// Gets or sets a short name for the host's temporary data folder, such as the suite's name.
    /// </summary>
    public string Name { get; set; } = "site";

    /// <summary>
    /// Gets or sets the time zone tenants are set up in, an IANA id such as <c>America/Los_Angeles</c>, or
    /// <see langword="null"/> for the machine's. A browser suite sets one other than UTC, so a time shown without
    /// conversion is wrong on every machine, CI runners included, and its "UTC" label is never right.
    /// </summary>
    public string SiteTimeZone { get; set; }

    /// <summary>
    /// Gets or sets the host environment. Defaults to <see cref="Environments.Development"/>.
    /// </summary>
    public string EnvironmentName { get; set; } = Environments.Development;

    /// <summary>
    /// Gets the application configuration entries, such as <c>OrchardCore:...</c> settings every tenant reads.
    /// </summary>
    public IDictionary<string, string> Configuration { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets whether Orchard Core's background service runs tenants' background tasks on their schedules. Turn it
    /// off when a task that fires mid-test would change the records the test asserts on; a test that needs a task then
    /// runs it itself inside <see cref="OrchardTestHost.InTenantAsync{T}(string, Func{IServiceProvider, Task{T}})"/>.
    /// </summary>
    public bool RunBackgroundTasks { get; set; } = true;

    /// <summary>
    /// Gets or sets the clock the tenants' dates follow, or <see langword="null"/> for the real time. Sign-in cookies,
    /// OpenID tokens and protected data keep the real time.
    /// </summary>
    public SimulationClock Clock { get; set; }

    /// <summary>
    /// Gets or sets the recorder that catches the emails, text messages, notifications and HTTP requests the tenants send,
    /// or <see langword="null"/> to let them go out as they would on a site.
    /// </summary>
    public OutboundRecorder Outbound { get; set; }

    /// <summary>
    /// Gets or sets the snapshot the host starts with, or <see langword="null"/> to start empty. The tenant of the snapshot is
    /// set up already, and the clock starts at the snapshot's time. The host needs the same application assembly as the one
    /// that took it.
    /// </summary>
    public TenantSnapshot Snapshot { get; set; }

    /// <summary>
    /// Gets or sets a callback that configures Orchard Core, such as adding tenant services every tenant gets.
    /// </summary>
    public Action<OrchardCoreBuilder> ConfigureOrchard { get; set; }

    /// <summary>
    /// Gets or sets a callback that adds host-level services outside Orchard Core.
    /// </summary>
    public Action<IServiceCollection> ConfigureServices { get; set; }

    /// <summary>
    /// Gets or sets a callback that adds middleware ahead of Orchard Core's pipeline, as a site's Program.cs would.
    /// </summary>
    public Action<WebApplication> ConfigurePipeline { get; set; }
}
