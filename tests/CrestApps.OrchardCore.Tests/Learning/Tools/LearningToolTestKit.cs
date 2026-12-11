using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.Users;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Learning.Tools;

/// <summary>
/// What the Learning AI tool tests share: the caller published through <see cref="IUserAccessor"/> as the chat does, a
/// user directory, a local clock in New York, and readers for the tools, record kinds and agents a startup registers.
/// </summary>
internal static class LearningToolTestKit
{
    public const string TimeZoneId = "America/New_York";

    public static ClaimsPrincipal Anonymous { get; } = new(new ClaimsIdentity());

    /// <summary>
    /// Registers the doubles every Learning tool needs.
    /// </summary>
    public static LearningPeople AddToolServices(IServiceCollection services, LearningPeople users = null)
    {
        users ??= new LearningPeople();

        services.AddScoped<TestUserAccessor>();
        services.AddScoped<IUserAccessor>(provider => provider.GetRequiredService<TestUserAccessor>());
        services.RemoveAll<IUserSearchService>();
        services.AddSingleton<IUserSearchService>(users);
        services.RemoveAll<ILocalClock>();
        services.AddSingleton<ILocalClock>(new NewYorkLocalClock());

        return users;
    }

    /// <summary>
    /// A signed-in person with permissions (by name) and roles ("role:Name").
    /// </summary>
    public static ClaimsPrincipal User(string userId, params string[] permissionsOrRoles)
        => CalendarTestHarness.User(userId, permissionsOrRoles);

    /// <summary>
    /// Runs a tool in a scope of the harness, as the given caller, and commits the scope.
    /// </summary>
    public static Task<object> InvokeAsync(CalendarTestHarness harness, AIFunction tool, ClaimsPrincipal user, Dictionary<string, object> arguments = null)
        => harness.RunAsync(async services =>
        {
            services.GetRequiredService<TestUserAccessor>().User = user;

            return await tool.InvokeAsync(new AIFunctionArguments(arguments ?? []) { Services = services }, TestContext.Current.CancellationToken);
        });

    /// <summary>
    /// Reads a tool's JSON answer.
    /// </summary>
    public static JsonElement Parse(object result)
    {
        var text = Assert.IsType<string>(result);

        Assert.True(text.StartsWith('{'), text);

        return JsonElement.Parse(text);
    }

    /// <summary>
    /// The tools a startup registers.
    /// </summary>
    public static IReadOnlyDictionary<string, AIToolDefinitionEntry> GetTools(Type startupType)
    {
        using var provider = Configure(startupType);

        return provider.GetRequiredService<IOptions<AIToolDefinitionOptions>>().Value.Tools;
    }

    /// <summary>
    /// The record kinds a startup registers.
    /// </summary>
    public static IReadOnlyDictionary<string, AIRecordKind> GetKinds(Type startupType)
    {
        using var provider = Configure(startupType);

        return provider.GetRequiredService<IOptions<AIRecordKindOptions>>().Value.Kinds;
    }

    /// <summary>
    /// The agents a startup adds.
    /// </summary>
    public static IReadOnlyDictionary<string, AIAgentDefinition> GetAgents(Type startupType)
    {
        using var provider = Configure(startupType);

        return provider.GetRequiredService<IOptions<AIAgentOptions>>().Value.Agents;
    }

    /// <summary>
    /// The feature a startup is on and the features it requires.
    /// </summary>
    public static (string Feature, string[] Required) GetFeatures(Type startupType)
    {
        var feature = startupType.GetCustomAttributes(typeof(FeatureAttribute), inherit: false).Cast<FeatureAttribute>().SingleOrDefault()?.FeatureName;
        var required = startupType.GetCustomAttributes(typeof(RequireFeaturesAttribute), inherit: false).Cast<RequireFeaturesAttribute>().SelectMany(attribute => attribute.RequiredFeatureNames).ToArray();

        return (feature, required);
    }

    private static ServiceProvider Configure(Type startupType)
    {
        var services = new ServiceCollection();
        var localizer = Activator.CreateInstance(typeof(PassThroughLocalizer<>).MakeGenericType(startupType));
        var startup = (StartupBase)Activator.CreateInstance(startupType, localizer);

        startup.ConfigureServices(services);

        return services.BuildServiceProvider();
    }

    /// <summary>
    /// People found by id, user name, e-mail or display name, as the site's user search finds them.
    /// </summary>
    public sealed class LearningPeople : IUserSearchService
    {
        private readonly Dictionary<string, UserSearchResult> _users = new(StringComparer.Ordinal);

        public void Set(string userId, string displayName, string email)
            => _users[userId] = new UserSearchResult { UserId = userId, UserName = userId, NormalizedUserName = userId.ToUpperInvariant(), DisplayName = displayName, Email = email, IsEnabled = true };

        public Task<IReadOnlyList<UserSearchResult>> SearchAsync(UserSearchQuery query, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<UserSearchResult>>([.. _users.Values.Where(user => string.IsNullOrEmpty(query?.Text)
                || user.UserName.Contains(query.Text, StringComparison.OrdinalIgnoreCase)
                || user.DisplayName.Contains(query.Text, StringComparison.OrdinalIgnoreCase)
                || (query.MatchEmail && user.Email.Contains(query.Text, StringComparison.OrdinalIgnoreCase)))]);

        public Task<IReadOnlyList<UserSearchResult>> GetAsync(IEnumerable<string> userIds, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<UserSearchResult>>([.. (userIds ?? []).Where(id => id is not null && _users.ContainsKey(id)).Select(id => _users[id])]);
    }

    public sealed class TestUserAccessor : IUserAccessor
    {
        public ClaimsPrincipal User { get; set; }
    }

    // New York, as the site: November is UTC-5.
    private sealed class NewYorkLocalClock : ILocalClock
    {
        private static readonly TimeZoneInfo _zone = TimeZoneInfo.FindSystemTimeZoneById(TimeZoneId);

        public Task<DateTimeOffset> GetLocalNowAsync()
            => ConvertToLocalAsync(new DateTimeOffset(LearningTestHarness.Now));

        public Task<ITimeZone> GetLocalTimeZoneAsync()
            => Task.FromResult(Mock.Of<ITimeZone>(zone => zone.TimeZoneId == TimeZoneId));

        public Task<DateTimeOffset> ConvertToLocalAsync(DateTimeOffset utcDateTime)
            => Task.FromResult(TimeZoneInfo.ConvertTime(utcDateTime, _zone));

        public Task<DateTime> ConvertToUtcAsync(DateTime dateTimeLocal)
            => Task.FromResult(TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(dateTimeLocal, DateTimeKind.Unspecified), _zone));
    }

    private sealed class PassThroughLocalizer<T> : IStringLocalizer<T>
    {
        public LocalizedString this[string name]
            => new(name, name);

        public LocalizedString this[string name, params object[] arguments]
            => new(name, string.Format(CultureInfo.InvariantCulture, name, arguments));

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures)
            => [];
    }
}
