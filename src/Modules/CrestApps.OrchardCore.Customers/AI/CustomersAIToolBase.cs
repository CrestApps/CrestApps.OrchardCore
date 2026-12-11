using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Addresses.Core.Editing;
using CrestApps.OrchardCore.Addresses.Models;
using CrestApps.OrchardCore.Api;
using CrestApps.OrchardCore.Customers.Core;
using CrestApps.OrchardCore.Customers.Core.Models;
using CrestApps.OrchardCore.Customers.Core.Services;
using CrestApps.OrchardCore.Customers.Services;
using CrestApps.OrchardCore.Customers.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Environment.Shell;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Customers.AI;

/// <summary>
/// A customer AI tool. It acts as the person using the AI: it refuses a caller who is not signed in or who lacks the
/// permission of the Customers page it stands for (<see cref="CustomerPermissions.ViewCustomers"/> to read,
/// <see cref="CustomerPermissions.ManageCustomers"/> to change) before it reads an argument, and refuses any argument its
/// schema does not declare. Results are built from an explicit list of fields; a customer record is never serialized.
/// </summary>
internal abstract class CustomersAIToolBase : AIFunction
{
    /// <summary>
    /// The answer to a caller who is not signed in or lacks the permission.
    /// </summary>
    public const string NotAllowedMessage = "You are not allowed to use this function.";

    /// <summary>
    /// The default number of entries a list returns.
    /// </summary>
    protected const int DefaultPageSize = 20;

    /// <summary>
    /// The most entries a list returns.
    /// </summary>
    protected const int MaxPageSize = 50;

    /// <summary>
    /// The longest idempotency key a balance tool takes.
    /// </summary>
    protected const int MaxKeyLength = 128;

    private static readonly TimeSpan _keyLifetime = TimeSpan.FromHours(24);

    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private HashSet<string> _argumentNames;

    /// <inheritdoc/>
    public override IReadOnlyDictionary<string, object> AdditionalProperties { get; } = new Dictionary<string, object>
    {
        ["Strict"] = false,
    };

    /// <summary>
    /// Gets the permission the caller needs.
    /// </summary>
    protected abstract Permission Permission { get; }

    /// <inheritdoc/>
    protected override async ValueTask<object> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(arguments);
        ArgumentNullException.ThrowIfNull(arguments.Services);

        var services = arguments.Services;
        var caller = GetCaller(services);

        if (caller is null || !await IsAuthorizedAsync(services, caller, Permission))
        {
            return NotAllowedMessage;
        }

        _argumentNames ??= GetArgumentNames(JsonSchema);

        if (arguments.Keys.FirstOrDefault(name => !_argumentNames.Contains(name)) is { } unknown)
        {
            return DescribeUnknownArgument(unknown);
        }

        return await InvokeAsync(arguments, services, caller, cancellationToken);
    }

    /// <summary>
    /// Gets the answer to an argument the tool's schema does not declare. A tool overrides it to say where a field it no
    /// longer takes is changed instead.
    /// </summary>
    /// <param name="name">The argument's name.</param>
    /// <returns>The sentence the tool returns; nothing is done.</returns>
    protected virtual string DescribeUnknownArgument(string name)
        => $"Nothing was done: '{name}' is not an argument of {Name}. Use only the arguments the tool declares.";

    /// <summary>
    /// Runs the tool for a signed-in caller who has the permission.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tool's result.</returns>
    protected abstract Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken);

    /// <summary>
    /// Gets the signed-in caller: the user the chat hubs publish through <see cref="IUserAccessor"/>, or the request's user.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <returns>The caller, or <see langword="null"/> when nobody is signed in.</returns>
    protected static ClaimsPrincipal GetCaller(IServiceProvider services)
    {
        var user = services.GetService<IUserAccessor>()?.User
            ?? services.GetService<IHttpContextAccessor>()?.HttpContext?.User;

        return user?.Identity?.IsAuthenticated == true
            ? user
            : null;
    }

    /// <summary>
    /// Checks a permission for the caller.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="permission">The permission.</param>
    /// <returns><see langword="true"/> when the caller has the permission.</returns>
    protected static async Task<bool> IsAuthorizedAsync(IServiceProvider services, ClaimsPrincipal caller, Permission permission)
    {
        var authorizationService = services.GetService<IAuthorizationService>();

        return authorizationService is not null && await authorizationService.AuthorizeAsync(caller, permission);
    }

    /// <summary>
    /// Finds a customer by the id given in <c>customerId</c>.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="arguments">The arguments.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The customer, or the sentence that says it was not found.</returns>
    protected static async Task<(Customer Customer, string Error)> FindCustomerAsync(IServiceProvider services, AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var customerId = ReadString(arguments, "customerId");
        var customer = customerId is null ? null : await services.GetRequiredService<ICustomerStore>().FindByIdAsync(customerId, cancellationToken);

        return customer is null
            ? (null, $"Nothing was done: no customer has the id '{customerId}'. Use listCustomers to find it.")
            : (customer, null);
    }

    /// <summary>
    /// Saves a changed customer and writes it at once, so a change someone else made meanwhile is found now and not after
    /// the tool answered. The customer store refuses to overwrite such a change.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="customer">The customer.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="null"/> when it was saved, or the sentence that says it was not.</returns>
    protected static async Task<string> SaveCustomerAsync(IServiceProvider services, Customer customer, CancellationToken cancellationToken)
    {
        try
        {
            await services.GetRequiredService<ICustomerStore>().UpdateAsync(customer, cancellationToken);

            if (services.GetService<ISession>() is { } session)
            {
                await session.SaveChangesAsync(cancellationToken);
            }

            return null;
        }
        catch (ConcurrencyException)
        {
            return "Nothing was saved: someone else changed this customer at the same time. Read it again with getCustomer and retry.";
        }
    }

    /// <summary>
    /// Builds the address book form from a tool's <c>label</c>, <c>address</c>, <c>isDefaultBilling</c> and
    /// <c>isDefaultShipping</c> arguments, as the address editor fills it before the person types: a field left out keeps
    /// the entry's value, a new address starts with the customer's name, company and phone, the customer's first address
    /// becomes their default, and a changed address keeps its recipient and phone. The address book checks the form when
    /// it is saved (<see cref="CustomerAddressBook"/>).
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="customer">The customer whose book it is.</param>
    /// <param name="existing">The entry being changed, or <see langword="null"/> for a new one.</param>
    /// <returns>The form, whose <c>Address</c> is <see langword="null"/> when no address was given, or the sentence that says the address can't be read.</returns>
    protected static (CustomerAddressViewModel Model, string Error) BuildAddressForm(AIFunctionArguments arguments, Customer customer, CustomerAddress existing)
    {
        ArgumentNullException.ThrowIfNull(customer);

        var model = new CustomerAddressViewModel
        {
            Label = Has(arguments, "label") ? ReadString(arguments, "label") : existing?.Label,
            IsDefaultBilling = Has(arguments, "isDefaultBilling")
                ? ReadBool(arguments, "isDefaultBilling") == true
                : existing is null ? customer.GetDefaultBillingAddress() is null : string.Equals(customer.DefaultBillingAddressId, existing.AddressId, StringComparison.Ordinal),
            IsDefaultShipping = Has(arguments, "isDefaultShipping")
                ? ReadBool(arguments, "isDefaultShipping") == true
                : existing is null ? customer.GetDefaultShippingAddress() is null : string.Equals(customer.DefaultShippingAddressId, existing.AddressId, StringComparison.Ordinal),

            // The form starts with an empty address editor; no address given is told apart from an empty one.
            Address = null,
        };

        if (ReadJson(arguments, "address") is not { } addressJson)
        {
            return (model, null);
        }

        if (!AddressArguments.TryRead(addressJson, includeRecipient: true, out var entered, out var addressError))
        {
            return (null, addressError);
        }

        // What the editor would show before the person typed: a new address starts with the customer's own details,
        // a changed one keeps its recipient and phone.
        var start = existing?.Address ?? CustomerAddressBook.NewAddressFor(customer);
        var editor = AddressEditorViewModel.From(entered);

        editor.Name ??= start?.Name;
        editor.Company ??= start?.Company;
        editor.Phone ??= start?.Phone;
        model.Address = editor;

        return (model, null);
    }

    /// <summary>
    /// Writes the errors a form check left, as one sentence.
    /// </summary>
    /// <param name="modelState">The form's state.</param>
    /// <returns>The errors.</returns>
    protected static string DescribeErrors(ModelStateDictionary modelState)
        => string.Join(" ", (modelState?.Values ?? []).SelectMany(entry => entry.Errors).Select(entry => entry.ErrorMessage).Where(message => !string.IsNullOrEmpty(message)).Distinct(StringComparer.Ordinal));

    /// <summary>
    /// Gets the name the privacy log and the credit and points activity record the caller by.
    /// </summary>
    /// <param name="caller">The caller.</param>
    /// <returns>The caller's user name.</returns>
    protected static string GetActor(ClaimsPrincipal caller)
        => caller?.Identity?.Name;

    /// <summary>
    /// Reads the idempotency key argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <returns>The key, or <see langword="null"/> when it is missing or longer than <see cref="MaxKeyLength"/>.</returns>
    protected static string ReadKey(AIFunctionArguments arguments)
        => ReadString(arguments, "idempotencyKey") is { Length: <= MaxKeyLength } key ? key : null;

    /// <summary>
    /// Runs a balance change once per idempotency key, kept a day per site, tool and caller through
    /// <see cref="IdempotentOperation"/>, as <c>adjustGiftCardBalance</c> does: a repeated key returns the first answer
    /// without changing the balance again, the same key with other arguments is refused, and a key in use by a call still
    /// running is reported.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="caller">The caller.</param>
    /// <param name="key">The idempotency key, already checked.</param>
    /// <param name="fingerprint">What the call asks for, which a retry with the same key must match.</param>
    /// <param name="operation">The change; its answer says whether it is final and kept.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The answer.</returns>
    protected async Task<string> RunOnceAsync(
        IServiceProvider services,
        ClaimsPrincipal caller,
        string key,
        string fingerprint,
        Func<CancellationToken, Task<IdempotentOperationAnswer>> operation,
        CancellationToken cancellationToken)
    {
        var cache = services.GetService<IDistributedCache>();
        var locks = services.GetService<IDistributedLock>();

        if (cache is null || locks is null)
        {
            return "Nothing was changed: the site can't keep idempotency keys right now, so a balance change from a chat can't be guarded against running twice. Change it on the customer's page.";
        }

        var scope = $"{services.GetService<ShellSettings>()?.Name}|ai-tool:{Name}|{caller.FindFirstValue(ClaimTypes.NameIdentifier) ?? caller.Identity?.Name}";

        // The tool calls of one chat message share the session. Write what earlier calls saved first, so a failed change
        // below undoes only itself.
        if (services.GetService<ISession>() is { } session)
        {
            await session.SaveChangesAsync(cancellationToken);
        }

        var outcome = await IdempotentOperation.RunAsync(cache, locks, scope, key, fingerprint, _keyLifetime, async token =>
        {
            try
            {
                return await operation(token);
            }
            catch (ConcurrencyException)
            {
                // Nothing was saved, so the key may be used again.
                await ResetSessionAsync(services);

                return new IdempotentOperationAnswer("Nothing was changed: the balance changed at the same moment, such as at a checkout. Read the customer again with getCustomer and retry in your next message.", Keep: false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // Whether the balance was saved is unknown, so the key stays used.
                await ResetSessionAsync(services);

                return new IdempotentOperationAnswer("Changing the balance stopped with an error, and whether it changed is unknown. Do not retry with this or another key; read the customer with getCustomer.", Keep: true);
            }
        }, cancellationToken);

        return outcome.Outcome switch
        {
            IdempotentOperationOutcome.Ran => outcome.Value,
            IdempotentOperationOutcome.Replayed => $"Nothing was changed again: the idempotency key '{key}' was already used for this change. The first call answered: {outcome.Value}",
            IdempotentOperationOutcome.Conflict => $"Nothing was changed: the idempotency key '{key}' was already used for a different change. Use a new key for a new change.",
            _ => $"Nothing was changed: a change with the idempotency key '{key}' is still running. Read the customer again with getCustomer in your next message.",
        };
    }

    /// <summary>
    /// Gets the path of a Customers admin page.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="routeName">The name of the admin route.</param>
    /// <param name="values">The route values.</param>
    /// <returns>The path, or <see langword="null"/> when there is no request to build it from.</returns>
    protected static string GetAdminPath(IServiceProvider services, string routeName, object values)
    {
        var httpContext = services.GetService<IHttpContextAccessor>()?.HttpContext;
        var linkGenerator = services.GetService<LinkGenerator>();

        if (httpContext is null || linkGenerator is null)
        {
            return null;
        }

        var routeValues = new RouteValueDictionary(values)
        {
            ["area"] = CustomersConstants.Features.Customers,
        };

        try
        {
            return linkGenerator.GetPathByRouteValues(httpContext, routeName, routeValues);
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes a UTC time in the caller's or the site's time zone.
    /// </summary>
    /// <param name="services">The services of the tool invocation.</param>
    /// <param name="utc">The UTC time, or <see langword="null"/>.</param>
    /// <returns>The local time with its offset, or <see langword="null"/>.</returns>
    protected static async Task<string> LocalTimeAsync(IServiceProvider services, DateTime? utc)
    {
        if (utc is null || utc.Value == default)
        {
            return null;
        }

        var localClock = services.GetService<ILocalClock>();

        if (localClock is null)
        {
            return null;
        }

        var local = await localClock.ConvertToLocalAsync(DateTime.SpecifyKind(utc.Value, DateTimeKind.Utc));

        return local.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Writes a result as JSON.
    /// </summary>
    /// <param name="value">The result, built from an explicit list of fields.</param>
    /// <returns>The JSON text.</returns>
    protected static string Json(object value)
        => JsonSerializer.Serialize(value, _jsonOptions);

    /// <summary>
    /// Parses a JSON schema.
    /// </summary>
    /// <param name="schema">The schema text.</param>
    /// <returns>The schema.</returns>
    protected static JsonElement Schema(string schema)
        => JsonSerializer.Deserialize<JsonElement>(schema);

    /// <summary>
    /// Gets whether an argument was given, even empty.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns><see langword="true"/> when the argument was given.</returns>
    protected static bool Has(AIFunctionArguments arguments, string name)
        => arguments is not null && arguments.ContainsKey(name);

    /// <summary>
    /// Reads an argument as JSON.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The value, or <see langword="null"/> when it is missing or null.</returns>
    protected static JsonElement? ReadJson(AIFunctionArguments arguments, string name)
    {
        if (arguments is null || !arguments.TryGetValue(name, out var value) || value is null)
        {
            return null;
        }

        var element = value is JsonElement json ? json : JsonSerializer.SerializeToElement(value);

        return element.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined ? null : element;
    }

    /// <summary>
    /// Reads a text argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The trimmed text, or <see langword="null"/> when it is missing or blank.</returns>
    protected static string ReadString(AIFunctionArguments arguments, string name)
    {
        if (ReadJson(arguments, name) is not { } element)
        {
            return null;
        }

        var text = element.ValueKind == JsonValueKind.String ? element.GetString() : element.ToString();

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    /// <summary>
    /// Reads a yes or no argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The value, or <see langword="null"/> when it is missing.</returns>
    protected static bool? ReadBool(AIFunctionArguments arguments, string name)
        => bool.TryParse(ReadString(arguments, name), out var value) ? value : null;

    /// <summary>
    /// Reads a whole number argument.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The number, or <see langword="null"/> when it is missing or not a whole number.</returns>
    protected static int? ReadInt(AIFunctionArguments arguments, string name)
        => int.TryParse(ReadString(arguments, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;

    /// <summary>
    /// Reads a number argument, given as a number or as text with a decimal point.
    /// </summary>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <returns>The number, or <see langword="null"/> when it is missing or not a number.</returns>
    protected static decimal? ReadDecimal(AIFunctionArguments arguments, string name)
    {
        if (ReadJson(arguments, name) is not { } element)
        {
            return null;
        }

        return element.ValueKind switch
        {
            JsonValueKind.Number when element.TryGetDecimal(out var number) => number,
            JsonValueKind.String when decimal.TryParse(element.GetString(), NumberStyles.Number & ~NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var number) => number,
            _ => null,
        };
    }

    /// <summary>
    /// Reads an argument that names one value of an enumeration, ignoring case.
    /// </summary>
    /// <typeparam name="TEnum">The enumeration.</typeparam>
    /// <param name="arguments">The arguments.</param>
    /// <param name="name">The argument's name.</param>
    /// <param name="allowed">The values the argument may take.</param>
    /// <param name="value">The value.</param>
    /// <returns><see langword="true"/> when the argument names one of the allowed values.</returns>
    protected static bool TryReadEnum<TEnum>(AIFunctionArguments arguments, string name, IEnumerable<TEnum> allowed, out TEnum value)
        where TEnum : struct, Enum
        => Enum.TryParse(ReadString(arguments, name), ignoreCase: true, out value) && allowed.Contains(value);

    // Undoes only the failed change: what earlier calls saved is already written, and the session stays usable for the
    // calls after this one.
    private static async Task ResetSessionAsync(IServiceProvider services)
    {
        if (services.GetService<ISession>() is { } session)
        {
            await session.ResetAsync();
        }
    }

    private static HashSet<string> GetArgumentNames(JsonElement schema)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);

        if (schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("properties", out var properties) && properties.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in properties.EnumerateObject())
            {
                names.Add(property.Name);
            }
        }

        return names;
    }
}
