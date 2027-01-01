using CrestApps.OrchardCore.Learning.Moodle.Moves.People;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.Localization;
using OrchardCore.Security.Services;
using OrchardCore.Users;
using OrchardCore.Users.Handlers;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using OrchardCore.Users.Services;
using YesSql;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// The users of a site for tests of a move: Orchard Core's own user store over the test database.
/// </summary>
internal static class MoodlePeopleTestServices
{
    public static Task<MoodleMoveHarness> CreateAsync(Action<IServiceCollection> configure = null, IReadOnlyList<ContentTypeDefinition> types = null, Func<ISchemaBuilder, Task> createSchema = null, global::YesSql.Indexes.IIndexProvider[] indexProviders = null, string[] collections = null)
        => MoodleMoveHarness.CreateAsync(
            configure: services =>
            {
                AddUsers(services, types ?? []);
                services.AddMoodlePeople();
                configure?.Invoke(services);
            },
            createSchema: async schema =>
            {
                await CreateSchemaAsync(schema);

                if (createSchema is not null)
                {
                    await createSchema(schema);
                }
            },
            indexProviders: [new UserIndexProvider(), new UserByLoginInfoIndexProvider(), .. indexProviders ?? []],
            collections: collections);

    public static Task AddUserAsync(this MoodleMoveHarness harness, string userId, string userName, string email, bool isConfirmed = true, params string[] roles)
        => harness.RunAsync(async services =>
        {
            var user = new User { UserId = userId, UserName = userName, Email = email, EmailConfirmed = isConfirmed, IsEnabled = true, RoleNames = [.. roles] };
            var result = await services.GetRequiredService<UserManager<IUser>>().CreateAsync(user, "Their-0wn-password!");

            Assert.True(result.Succeeded, string.Join(", ", result.Errors.Select(error => error.Code)));

            return true;
        });

    public static Task<IReadOnlyList<User>> ListUsersAsync(this MoodleMoveHarness harness)
        => harness.RunAsync<IReadOnlyList<User>>(async services => [.. (await services.GetRequiredService<ISession>().Query<User, UserIndex>().ListAsync(TestContext.Current.CancellationToken)).OrderBy(user => user.UserName, StringComparer.Ordinal)]);

    public static Task ChangeUserAsync(this MoodleMoveHarness harness, string userName, Action<User> change)
        => harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<UserManager<IUser>>();
            var user = (User)await manager.FindByNameAsync(userName);

            change(user);

            return await manager.UpdateAsync(user);
        });

    private static void AddUsers(IServiceCollection services, IReadOnlyList<ContentTypeDefinition> types)
    {
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddIdentityCore<IUser>(options => options.User.RequireUniqueEmail = true);
        services.AddScoped<IUserStore<IUser>>(provider => new UserStore(
            provider.GetRequiredService<ISession>(),
            provider.GetRequiredService<ILookupNormalizer>(),
            Mock.Of<IUserIdGenerator>(),
            NullLogger<UserStore>.Instance,
            provider.GetServices<IUserEventHandler>(),
            Mock.Of<IRoleService>(),
            provider.GetRequiredService<IDataProtectionProvider>()));

        var definitions = new Mock<IContentDefinitionManager>();

        definitions.Setup(manager => manager.ListTypeDefinitionsAsync()).ReturnsAsync(types);
        definitions.Setup(manager => manager.GetTypeDefinitionAsync(It.IsAny<string>())).ReturnsAsync((string name) => types.FirstOrDefault(type => type.Name == name));
        services.AddSingleton(definitions.Object);

        var contents = new Mock<IContentManager>();

        contents.Setup(manager => manager.NewAsync(It.IsAny<string>())).ReturnsAsync((string type) => new ContentItem { ContentType = type });
        services.AddSingleton(contents.Object);
        services.AddScoped<CustomUserSettingsService>();
        services.AddSingleton(Mock.Of<ILocalizationService>(service => service.GetSupportedCulturesAsync() == Task.FromResult(new[] { "en", "de", "pt-BR" })));
    }

    private static async Task CreateSchemaAsync(ISchemaBuilder schema)
    {
        // Orchard Core's Users migration creates the same columns.
        await schema.CreateMapIndexTableAsync<UserIndex>(table => table
            .Column<string>("UserId", column => column.WithLength(26))
            .Column<string>("NormalizedUserName", column => column.WithLength(255))
            .Column<string>("NormalizedEmail", column => column.WithLength(255))
            .Column<bool>("IsEnabled")
            .Column<bool>("IsLockoutEnabled")
            .Column<int>("AccessFailedCount")
            .Column<DateTime>("LockoutEndUtc"));
        await schema.CreateMapIndexTableAsync<UserByLoginInfoIndex>(table => table
            .Column<string>("LoginProvider")
            .Column<string>("ProviderKey"));
    }
}
