using System.Collections.Concurrent;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Builders;
using OrchardCore.Environment.Shell.Descriptor.Models;

namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// Starts tenants as the site does, except for one whose files are being copied: a request or a job that needs it waits.
/// </summary>
/// <param name="factory">The site's own factory.</param>
internal sealed class TenantStarts(IShellContextFactory factory) : IShellContextFactory
{
    private readonly Lock _lock = new();
    private readonly Dictionary<string, TaskCompletionSource> _held = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _starting = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, ShellContext> _last = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Keeps a tenant from starting until what is returned is disposed.
    /// </summary>
    /// <param name="tenantName">The tenant.</param>
    /// <returns>The hold, or <see langword="null"/> when the tenant runs or is starting.</returns>
    public IDisposable TryHold(string tenantName)
    {
        lock (_lock)
        {
            if (_held.ContainsKey(tenantName))
            {
                throw new InvalidOperationException($"The tenant '{tenantName}' is being copied already.");
            }

            // A context that was created and that the site has not taken over yet counts as well.
            if (_starting.GetValueOrDefault(tenantName) > 0 || (_last.TryGetValue(tenantName, out var context) && context.ServiceProvider is not null))
            {
                return null;
            }

            var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _held[tenantName] = released;

            return new Hold(this, tenantName, released);
        }
    }

    /// <inheritdoc/>
    public Task<ShellContext> CreateShellContextAsync(ShellSettings settings)
        => StartAsync(settings, () => factory.CreateShellContextAsync(settings));

    /// <inheritdoc/>
    public Task<ShellContext> CreateSetupContextAsync(ShellSettings settings)
        => StartAsync(settings, () => factory.CreateSetupContextAsync(settings));

    /// <inheritdoc/>
    public Task<ShellContext> CreateDescribedContextAsync(ShellSettings settings, ShellDescriptor shellDescriptor)
        => factory.CreateDescribedContextAsync(settings, shellDescriptor);

    private async Task<ShellContext> StartAsync(ShellSettings settings, Func<Task<ShellContext>> createAsync)
    {
        while (!TryEnter(settings.Name, out var held))
        {
            await held;
        }

        try
        {
            var context = await createAsync();
            _last[settings.Name] = context;

            return context;
        }
        finally
        {
            lock (_lock)
            {
                _starting[settings.Name]--;
            }
        }
    }

    private bool TryEnter(string tenantName, out Task held)
    {
        lock (_lock)
        {
            if (_held.TryGetValue(tenantName, out var released))
            {
                held = released.Task;

                return false;
            }

            held = Task.CompletedTask;
            _starting[tenantName] = _starting.GetValueOrDefault(tenantName) + 1;

            return true;
        }
    }

    private sealed class Hold(TenantStarts owner, string tenantName, TaskCompletionSource released) : IDisposable
    {
        public void Dispose()
        {
            lock (owner._lock)
            {
                owner._held.Remove(tenantName);
            }

            released.TrySetResult();
        }
    }
}
