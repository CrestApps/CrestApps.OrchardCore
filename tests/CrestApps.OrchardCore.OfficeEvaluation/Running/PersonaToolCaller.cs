using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Access;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// Calls the site's tools as a person, through the same checks a chat's calls go through.
/// </summary>
/// <param name="site">The site.</param>
/// <param name="userName">The user name of the person.</param>
internal sealed class PersonaToolCaller(OfficeSite site, string userName)
{
    /// <summary>
    /// Finds out whether the site has a tool of a name.
    /// </summary>
    public Task<bool> ExistsAsync(string tool)
        => RunAsync(services => Task.FromResult(services.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools.ContainsKey(tool)));

    /// <summary>
    /// Finds out whether a call of a tool is asked about first.
    /// </summary>
    public Task<bool> AsksAsync(string tool)
        => RunAsync(async services =>
        {
            var definition = GetDefinition(services, tool);
            var options = services.GetRequiredService<IOptions<AIToolApprovalOptions>>().Value;

            return definition.RequiresApproval
                ? definition.RequiresApprovalExplicit == true || !await options.RunsWithoutAskingAsync(tool, services)
                : options.AsksFirst(tool);
        });

    /// <summary>
    /// Finds out whether the person may make a call.
    /// </summary>
    public Task<bool> IsPermittedAsync(string tool, JsonObject arguments)
        => RunAsync(async services =>
        {
            var decision = await services.GetRequiredService<IAIToolAccessGate>().CanCallAsync(
                AIToolAccessSubject.ForDefinition(GetDefinition(services, tool)),
                AIToolCaller.From(services.GetRequiredService<IUserAccessor>()),
                CreateArguments(services, arguments));

            return decision.IsAllowed;
        });

    /// <summary>
    /// Makes a call in a scope of its own, as a turn of a chat does, and returns what the model would get back.
    /// </summary>
    public Task<string> CallAsync(string tool, JsonObject arguments)
        => RunAsync(async services =>
        {
            var definition = GetDefinition(services, tool);
            var tools = await services.GetRequiredService<IToolMaterializer>().MaterializeAsync(
                [
                    new ToolRegistryEntry
                    {
                        Id = tool,
                        Name = tool,
                        Source = ToolRegistryEntrySource.Local,
                        RequiresApproval = definition.RequiresApproval,
                        Kind = definition.Kind,
                        AccessSubject = AIToolAccessSubject.ForDefinition(definition),
                        CreateAsync = provider => ValueTask.FromResult(provider.GetKeyedService<AITool>(tool)),
                    },
                ],
                new ToolMaterializationOptions { SupportsToolApproval = true });

            if (tools.Tools.OfType<AIFunction>().SingleOrDefault() is not { } function)
            {
                return null;
            }

            var result = await function.InvokeAsync(CreateArguments(services, arguments));

            return result is string text ? text : JsonSerializer.Serialize(result);
        });

    private static AIToolDefinitionEntry GetDefinition(IServiceProvider services, string tool)
        => services.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools.GetValueOrDefault(tool)
            ?? throw new InvalidOperationException($"The site has no tool '{tool}'.");

    // A model's arguments reach a tool as JSON elements.
    private static AIFunctionArguments CreateArguments(IServiceProvider services, JsonObject arguments)
        => new((arguments ?? []).ToDictionary(argument => argument.Key, argument => (object)JsonSerializer.SerializeToElement(argument.Value)))
        {
            Services = services,
        };

    private Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> operation)
        => site.Host.InTenantAsync(OfficeSite.Tenant, async services =>
        {
            var user = await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName)
                ?? throw new InvalidOperationException($"The company has no login '{userName}'.");
            ClaimsPrincipal principal = await services.GetRequiredService<IUserClaimsPrincipalFactory<IUser>>().CreateAsync(user);

            services.GetRequiredService<IHttpContextAccessor>().HttpContext.User = principal;

            using (services.GetRequiredService<IUserAccessor>().BeginScope(principal))
            {
                return await operation(services);
            }
        });
}
