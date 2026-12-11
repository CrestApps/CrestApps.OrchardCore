using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Dispatch.Models;
using CrestApps.OrchardCore.Dispatch.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Workforce;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Dispatch.AI;

/// <summary>
/// A technician's own visit tool. It works only for the signed-in person, with the permission the Field page asks for
/// (Use workforce portal), on the staff member linked to their user, and never takes another person's ID: it acts on
/// their own visits through <see cref="IFieldSyncService"/>, as the technician app does.
/// </summary>
internal abstract class MyVisitToolBase : AIFunction
{
    /// <summary>
    /// What a tool says when nobody is signed in.
    /// </summary>
    public const string SignInRequired = "Only a signed-in technician can use this tool.";

    /// <summary>
    /// What a tool says when the signed-in person is not a staff member.
    /// </summary>
    public const string NotAWorker = "The signed-in user isn't linked to a staff member, so they have no visits.";

    /// <summary>
    /// The options the tools write their results with.
    /// </summary>
    protected static readonly JsonSerializerOptions JsonOptions = JsonSerializerOptions.Web;

    /// <inheritdoc />
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <summary>
    /// Gets what a tool says when the person lacks the Field page's permission.
    /// </summary>
    public static string NotAllowed
        => $"The user isn't allowed to do this: it needs the '{WorkforcePermissions.UseWorkforcePortal.Name}' permission.";

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        // The chat hubs publish the caller through IUserAccessor for the whole invocation; the request's user is the fallback.
        var published = arguments.Services?.GetService<IUserAccessor>()?.User;
        var user = published?.Identity?.IsAuthenticated == true
            ? published
            : arguments.Services?.GetService<IHttpContextAccessor>()?.HttpContext?.User;

        if (user?.Identity?.IsAuthenticated != true)
        {
            return SignInRequired;
        }

        if (!await arguments.Services.GetRequiredService<IAuthorizationService>().AuthorizeAsync(user, WorkforcePermissions.UseWorkforcePortal))
        {
            return NotAllowed;
        }

        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);
        var worker = string.IsNullOrEmpty(userId) ? null : await arguments.Services.GetRequiredService<IStaffMemberManager>().FindByUserIdAsync(userId, cancellationToken);

        if (worker is null)
        {
            return NotAWorker;
        }

        return await InvokeAsync(arguments, arguments.Services, user, worker, cancellationToken);
    }

    /// <summary>
    /// Runs the tool for the signed-in technician.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The request's services.</param>
    /// <param name="user">The person using the AI.</param>
    /// <param name="worker">Their staff member.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The tool's result.</returns>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, StaffMember worker, CancellationToken cancellationToken);

    /// <summary>
    /// Finds one of the technician's own visits by its number, its work order's number or its ID.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="worker">The technician.</param>
    /// <param name="reference">The visit's number (V-000012), its work order's (WO-000012) or its ID.</param>
    /// <param name="cancellationToken">A token to cancel the call.</param>
    /// <returns>The visit and, when it can't be used, why.</returns>
    protected static async Task<(ServiceVisit Visit, string Refused)> FindMyVisitAsync(IServiceProvider services, StaffMember worker, string reference, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reference))
        {
            return (null, "Give the visit's number, such as V-000012, from listMyVisits.");
        }

        var visit = await DispatchAdminTools.FindVisitAsync(services, reference, cancellationToken);

        // Someone else's visit is answered as if it didn't exist, so the tool never tells one technician about another's work.
        if (visit is null || !visit.WorkerIds.Contains(worker.ItemId))
        {
            return (null, $"'{reference}' isn't one of your visits. Use listMyVisits to find yours.");
        }

        return (visit, null);
    }

    /// <summary>
    /// Makes a change for the technician's outbox with a key of its own, as the app makes one for each tap.
    /// </summary>
    /// <param name="services">The request's services.</param>
    /// <param name="kind">The kind of change.</param>
    /// <param name="visit">The visit.</param>
    /// <returns>The change.</returns>
    protected static FieldCommand Command(IServiceProvider services, FieldCommandKind kind, ServiceVisit visit)
        => new()
        {
            Key = "ai-" + CrestApps.Core.UniqueId.GenerateId(),
            Kind = kind,
            VisitId = visit.ItemId,
            Utc = services.GetRequiredService<global::OrchardCore.Modules.IClock>().UtcNow,
        };

    /// <summary>
    /// Formats a stored time in the dispatch time zone, as the Field page shows it.
    /// </summary>
    /// <param name="utc">The time.</param>
    /// <param name="zone">The time zone.</param>
    /// <returns>The time as yyyy-MM-ddTHH:mm, or <see langword="null"/>.</returns>
    protected static string Local(DateTime? utc, string zone)
        => utc is { } value && value != default
            ? CalendarTime.ToLocal(DateTime.SpecifyKind(value, DateTimeKind.Utc), zone).ToString("yyyy-MM-dd'T'HH:mm", CultureInfo.InvariantCulture)
            : null;

    /// <summary>
    /// Parses a JSON schema.
    /// </summary>
    /// <param name="schema">The schema text.</param>
    /// <returns>The schema.</returns>
    protected static JsonElement Schema(string schema)
        => JsonSerializer.Deserialize<JsonElement>(schema);
}
