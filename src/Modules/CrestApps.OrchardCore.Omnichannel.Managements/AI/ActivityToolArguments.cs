using System.Security.Claims;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Staff.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Omnichannel.Managements.AI;

/// <summary>
/// Reads the arguments the tools that create, change and complete activities share: when, who, and which outcome.
/// </summary>
internal static class ActivityToolArguments
{
    /// <summary>
    /// Reads when an activity is due. A day without a time is refused, and so is a day that has passed: both are mostly
    /// a guess of the model.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="key">The argument's name.</param>
    /// <returns>The UTC time, <see langword="null"/> when none was given, or why it is refused.</returns>
    public static async Task<(DateTime? Utc, string Problem)> ReadDueAsync(IServiceProvider services, AIFunctionArguments arguments, string key)
    {
        var text = AIModuleTools.ReadString(arguments, key);

        if (text is null)
        {
            return (null, null);
        }

        var (isValid, utc) = await OmnichannelToolSupport.TryReadLocalDateTimeAsync(services, arguments, key);

        if (!isValid || !text.Contains(':', StringComparison.Ordinal))
        {
            return (null, $"{key} must be a day and a time such as 2026-11-18T09:00. Use 09:00 when the user named no time.");
        }

        var localClock = services.GetRequiredService<ILocalClock>();
        var today = (await localClock.GetLocalNowAsync()).Date;

        return (await localClock.ConvertToLocalAsync(utc.Value)).Date < today
            ? (null, $"{key} is in the past. Today is {today:yyyy-MM-dd}.")
            : (utc, null);
    }

    /// <summary>
    /// Finds the user an activity is assigned to.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="reference">The name, user name, email address or id, or <c>me</c>.</param>
    /// <param name="caller">The signed-in user.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The user's id, or why there is none.</returns>
    public static async Task<(string UserId, string Problem)> FindAssigneeAsync(IServiceProvider services, string reference, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var (person, problem) = await services.GetRequiredService<PersonLookup>().FindPersonAsync(reference, caller, cancellationToken);

        return person is null
            ? (null, problem)
            : person.IsEnabled
                ? (person.UserId, null)
                : (null, $"the account of '{person.UserName}' is turned off.");
    }

    /// <summary>
    /// Finds the disposition a text names among those an activity can be completed with.
    /// </summary>
    /// <param name="services">The services of the call.</param>
    /// <param name="activity">The activity, or one with the subject only.</param>
    /// <param name="reference">The name or the id, or <see langword="null"/> when none was given.</param>
    /// <returns>The disposition, or why it is refused; neither when none was given.</returns>
    public static async Task<(OmnichannelDisposition Disposition, string Problem)> FindDispositionAsync(IServiceProvider services, OmnichannelActivity activity, string reference)
    {
        if (reference is null)
        {
            return (null, null);
        }

        var offered = await SubjectDispositionRules.ListAsync(
            services.GetRequiredService<ISourceCatalog<SubjectAction>>(),
            services.GetRequiredService<INamedCatalog<OmnichannelDisposition>>(),
            activity);
        var disposition = offered.FirstOrDefault(entry => entry.ItemId == reference)
            ?? offered.FirstOrDefault(entry => string.Equals(entry.Name, reference, StringComparison.OrdinalIgnoreCase));

        return disposition is null
            ? (null, $"the disposition '{reference}' is not one the subject '{activity.SubjectContentType}' offers. It offers: {(offered.Count == 0 ? "none" : string.Join(", ", offered.Select(entry => entry.Name)))}.")
            : (disposition, null);
    }
}
