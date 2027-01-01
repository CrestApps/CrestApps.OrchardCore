using System.Globalization;
using System.Text.Json;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Scheduling.Core.Services;
using CrestApps.OrchardCore.Scheduling.Models;
using CrestApps.OrchardCore.Scheduling.Services;
using CrestApps.OrchardCore.Throttling;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Scheduling.AI;

/// <summary>
/// Books an appointment for the customer.
/// </summary>
public sealed class BookAppointmentTool : SchedulingAIToolBase
{
    /// <summary>
    /// The tool's name.
    /// </summary>
    public const string ToolName = "bookAppointment";

    private static readonly JsonElement _schema = Schema("""
    {
      "type": "object",
      "properties": {
        "appointmentTypeId": { "type": "string" },
        "startUtc": { "type": "string", "description": "The startUtc findAppointmentSlots returned." },
        "customerName": { "type": "string" },
        "customerEmail": { "type": "string", "description": "Required when a customer books for themselves, as on the public booking page." },
        "customerPhone": { "type": "string" },
        "notes": { "type": "string" }
      },
      "required": ["appointmentTypeId", "startUtc", "customerName"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc />
    public override string Name => ToolName;

    /// <inheritdoc />
    public override string Description => "Books an appointment at an open time. Read the time back to the customer and get a clear yes first. If the result says it waits for confirmation, tell the customer it is requested, not booked.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);

        var managesAppointments = await ManagesAppointmentsAsync(arguments.Services);
        var type = await FindTypeAsync(arguments.Services, Read(arguments, "appointmentTypeId"), managesAppointments);

        if (type is null || !DateTimeOffset.TryParse(Read(arguments, "startUtc"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var start))
        {
            return "Give a bookable appointmentTypeId and the startUtc of an open time.";
        }

        var customerEmail = Read(arguments, "customerEmail");

        // A customer's booking counts once it has the email address the booking page asks for, as there.
        if (!managesAppointments && !string.IsNullOrWhiteSpace(customerEmail) &&
            await CountAsync(arguments.Services, cancellationToken) is { Allowed: false } refused)
        {
            var minutes = ThrottlingServiceCollectionExtensions.GetMinutesToWait(refused.RetryAfter);

            return string.Create(CultureInfo.InvariantCulture, $"Not booked: too many bookings were made in a short time. The customer can try again in {minutes} minute(s).");
        }

        var result = await arguments.Services.GetRequiredService<IAppointmentService>().BookAsync(new AppointmentRequest
        {
            AppointmentTypeId = type.ItemId,
            StartUtc = start.UtcDateTime,
            CustomerName = Read(arguments, "customerName"),
            CustomerEmail = customerEmail,
            CustomerPhone = Read(arguments, "customerPhone"),
            Notes = Read(arguments, "notes"),
            Source = "AI",
            Actor = "AI",
            // A customer books as on the public booking page: the type's limit of upcoming appointments per customer applies.
            SelfService = !managesAppointments,
        }, cancellationToken);

        if (!result.Succeeded)
        {
            return "Not booked: " + string.Join(" ", result.Errors);
        }

        var resources = await arguments.Services.GetRequiredService<SchedulingResourceStore>().GetAsync(result.Appointment.ResourceIds, cancellationToken);

        return JsonSerializer.Serialize(new
        {
            appointmentId = result.Appointment.ItemId,
            with = result.Appointment.ResourceIds.Select(id => resources.FirstOrDefault(resource => resource.ItemId == id)?.Name).Where(name => name is not null).ToList(),
            manageCode = result.Appointment.ManageToken,
            status = result.Appointment.Status == AppointmentStatus.Requested ? "Requested: waits for confirmation" : result.Appointment.Status.ToString(),
            start = await LocalAsync(arguments.Services, result.Appointment.StartUtc),
        }, JsonOptions);
    }

    // Counts under the policies of the booking page. Where the request is the customer's own, it counts by the page's keys, so
    // that both count together.
    private static Task<AttemptLimitResult> CountAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        var conversation = AIConversationScope.Resolve();

        // Staff who try an assistant out take nothing from the customers' number.
        if (conversation?.IsSimulation == true)
        {
            return Task.FromResult(AttemptLimitResult.Unlimited);
        }

        var limiter = services.GetRequiredService<IAttemptLimiter>();

        if (conversation is { Channel: not AIConversationChannels.Chat })
        {
            return limiter.AcquireAsync(SchedulingConstants.AttemptPolicies.BookingNetwork, GetCustomerKey(conversation), cancellationToken);
        }

        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;
        var caller = AIToolCallerPrincipal.Get(services);

        // A browser key stands in a web page, so its request comes from the visitor's own browser.
        var hasBrowserKey = caller?.HasClaim(claim => claim.Type == AIApiKeys.ProfileClaimType) == true;

        // A storefront page and a chat run the tool in the customer's own request. An MCP or A2A client, a server key and a
        // workflow speak for many customers, and the work after a chat runs in anyone's request. They count by the address,
        // with the number of an address that many visitors share, and apart from the visitors at that address.
        var isCustomersRequest = AIToolCallPath.Entry switch
        {
            AIToolCallPath.WebMcp => true,
            AIToolCallPath.Mcp or AIToolCallPath.A2A or AIToolCallPath.PostSession => false,
            _ => conversation is not null && (hasBrowserKey || !AIToolCallerPrincipal.IsApplication(caller)),
        };

        if (!isCustomersRequest)
        {
            return limiter.AcquireAsync(SchedulingConstants.AttemptPolicies.BookingProxy, "client:" + ClientNetworkKey.NetworkOnly(httpContext), cancellationToken);
        }

        // A chat goes on for a while after its page went away. Its session keeps a hash of the address it was started from, or
        // only the address itself when the site stores it as plain text. The chats that keep neither count together.
        if (httpContext is null && conversation is not null)
        {
            var network = conversation.Session?.RemoteAddressHash;

            if (string.IsNullOrEmpty(network))
            {
                network = ClientNetworkKey.FromAddress(conversation.Session?.RemoteAddress);
            }

            return limiter.AcquireAsync(SchedulingConstants.AttemptPolicies.BookingNetwork, "chat:" + network, cancellationToken);
        }

        // The key signs its visitors in as one user, so none of them counts by an account.
        if (hasBrowserKey)
        {
            var isSharedNetwork = httpContext?.Connection.RemoteIpAddress is null || ClientNetworkKey.IsUnappliedPrivateProxy(httpContext);

            return limiter.AcquireAsync(
                isSharedNetwork ? SchedulingConstants.AttemptPolicies.BookingProxy : SchedulingConstants.AttemptPolicies.BookingNetwork,
                ClientNetworkKey.NetworkOnly(httpContext),
                cancellationToken);
        }

        return limiter.AcquireForShopperAndSharedNetworkAsync(
            SchedulingConstants.AttemptPolicies.BookingNetwork,
            SchedulingConstants.AttemptPolicies.BookingProxy,
            httpContext,
            cancellationToken);
    }

    // A call, a text or an e-mail runs in the request of its provider or of a staff member, which says nothing of the customer.
    // A text or an e-mail names its sender, who can start another conversation at any time. A call may hide its number, so each
    // call counts on its own.
    private static string GetCustomerKey(AIConversationContext conversation)
        => conversation.Channel != AIConversationChannels.Phone && !string.IsNullOrWhiteSpace(conversation.CustomerAddress)
            ? "customer:" + conversation.CustomerAddress.Trim().ToUpperInvariant()
            : "conversation:" + (conversation.Session?.SessionId ?? conversation.ActivityId);
}
