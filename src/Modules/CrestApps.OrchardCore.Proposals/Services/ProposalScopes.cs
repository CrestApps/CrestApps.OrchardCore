using CrestApps.OrchardCore.Agreements.Core.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Proposals.Services;

/// <summary>
/// Runs a step of a proposal in a scope of its own, whose session holds only what that step reads and is saved when it ends.
/// A step that calls a service that commits can't leave an object of the caller detached this way.
/// </summary>
internal sealed class ProposalScopes
{
    private readonly IServiceProvider _services;

    public ProposalScopes(IServiceProvider services)
    {
        _services = services;
    }

    public Task RunAsync(Func<IServiceProvider, Task> work)
        => AgreementScopes.RunAsync(_services, work);

    public async Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> work)
    {
        T result = default;

        // Not the method above: an assignment has a value, so the compiler would choose this overload again.
        await AgreementScopes.RunAsync(_services, async services => { result = await work(services); });

        return result;
    }

    /// <summary>
    /// Runs a step of the conversion, which the site makes: staff decided everything in it with their own permissions when
    /// they sent the proposal. Whoever is behind the request, the client or the background task, may do nothing by themselves.
    /// </summary>
    public async Task<T> RunForSiteAsync<T>(Func<IServiceProvider, Task<T>> work)
    {
        T result = default;

        await AgreementScopes.RunForSiteAsync(_services, async services => { result = await work(services); });

        return result;
    }

    public static T Get<T>(IServiceProvider services)
        => services.GetRequiredService<T>();
}
