using System.Security.Claims;
using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.AspNetCore.Http;
using OrchardCore;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// Writes what happened to an estimate, and who did it, into its history.
/// </summary>
public sealed class EstimateHistory
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="EstimateHistory"/> class.
    /// </summary>
    public EstimateHistory(
        IHttpContextAccessor httpContextAccessor,
        IClock clock)
    {
        _httpContextAccessor = httpContextAccessor;
        _clock = clock;
    }

    /// <summary>
    /// Adds an event.
    /// </summary>
    /// <param name="estimate">The estimate.</param>
    /// <param name="kind">The kind of event (<see cref="DocumentEventKinds"/>).</param>
    /// <param name="message">What happened.</param>
    /// <param name="actorName">Who did it; <see langword="null"/> for the signed-in user.</param>
    public void Add(Estimate estimate, string kind, string message, string actorName = null)
    {
        var user = _httpContextAccessor.HttpContext?.User;

        estimate.History.Add(new DocumentEvent
        {
            Id = IdGenerator.GenerateId(),
            Kind = kind,
            CreatedUtc = _clock.UtcNow,
            ActorId = actorName is null ? user?.FindFirstValue(ClaimTypes.NameIdentifier) : null,
            ActorName = actorName ?? user?.Identity?.Name,
            Message = message,
        });
    }
}
