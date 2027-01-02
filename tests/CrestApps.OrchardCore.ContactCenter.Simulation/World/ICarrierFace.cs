using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// How the application sees the simulated carrier: through contracts alone, or through a real adapter that talks HTTP.
/// </summary>
public interface ICarrierFace
{
    /// <summary>
    /// Gets the technical name of the provider the application uses.
    /// </summary>
    string ProviderName { get; }

    /// <summary>
    /// Gets the features of the provider.
    /// </summary>
    IReadOnlyList<string> Features { get; }

    /// <summary>
    /// Gets what the application asked the carrier for that nobody simulates.
    /// </summary>
    IReadOnlyList<string> UnknownRequests { get; }

    /// <summary>
    /// Registers what takes the place of the real carrier.
    /// </summary>
    /// <param name="services">The services of the site.</param>
    void AddServices(IServiceCollection services);

    /// <summary>
    /// Sets the provider up, as an administrator does.
    /// </summary>
    /// <param name="services">The services of the site.</param>
    Task SetUpAsync(IServiceProvider services);

    /// <summary>
    /// Starts a run with its own carrier.
    /// </summary>
    /// <param name="site">The site.</param>
    void Start(SimulatedSite site);

    /// <summary>
    /// Brings a message of the carrier to the application.
    /// </summary>
    /// <param name="notice">The message.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task DeliverAsync(CarrierNotice notice, CancellationToken cancellationToken);

    /// <summary>
    /// An agent's soft phone connects.
    /// </summary>
    /// <param name="userId">The agent's user id.</param>
    /// <param name="connectionId">The connection of the page the phone is in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task OpenPhoneAsync(string userId, string connectionId, CancellationToken cancellationToken);

    /// <summary>
    /// The server notices that the page of a soft phone is gone.
    /// </summary>
    /// <param name="userId">The agent's user id.</param>
    /// <param name="connectionId">The connection of the page the phone was in.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    Task ClosePhoneAsync(string userId, string connectionId, CancellationToken cancellationToken);
}
