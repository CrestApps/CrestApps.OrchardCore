using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Moves.People;
using CrestApps.OrchardCore.Users.Core.LegacyPasswords;
using CrestApps.OrchardCore.Users.LegacyPasswords;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// The password of Moodle at the first sign-in here, with ASP.NET Core Identity's own checks over the test database.
/// </summary>
public sealed class MoodlePasswordTests
{
    private const string Hash = "$6$saltstring$svn8UoSVapNtMuq1ukKS4tPQd8iKwSMHWjl/O817G3uBnIFNjnQJuesI68u4OTLiBFdcbYEdFCoEOfaS35inz1";
    private const string Password = "Hello world!";
    private const string NewHash = "$6$rounds=5000$ijklmnop$pNdJIwQJSwPIsfciilthMvBqPTRFHMfsIS2wInbxpHs35otwYE8QTFw1aSEJtBIIxcDppz6OHfsjqyvDSwxVi/";
    private const string NewPassword = "Changed-in-Moodle1!";
    private const string PepperedHash = "$6$rounds=5000$abcdefgh$GJzkpNaPRKATYh6L57LA/hCC4u9fvVlgOAKRCdBt2eqTrvJbNtzgilJDleNh/TCk2ZzPxdizh0mQRL8bAXVk31";
    private const string PepperedPassword = "Lab-Pass1!";
    private const string Pepper = "LAB-pepper#1";

    private static readonly Dictionary<string, string> _keep = new() { [MoodlePeopleAnswers.Password] = MoodlePeopleAnswers.Keep };

    [Fact]
    public async Task ThePassword_OfMoodle_WorksOnce_AndBecomesTheSitesOwn()
    {
        await using var harness = await CreateAsync();

        Assert.Equal(["3:Created"], await harness.CarryAsync(MoodleTables.Users, Person(Hash), _keep));

        var carried = Assert.Single(await harness.ListUsersAsync()).PasswordHash;

        // Whoever reads the user, such as an export, finds nothing that can be tried out elsewhere.
        Assert.DoesNotContain("svn8UoSV", System.Text.Encoding.Latin1.GetString(Convert.FromBase64String(carried)), StringComparison.Ordinal);
        Assert.Equal(1, await CountAsync(harness));
        Assert.False(await CheckAsync(harness, "ada", "hello world!"));
        Assert.Equal(carried, Assert.Single(await harness.ListUsersAsync()).PasswordHash);

        Assert.True(await CheckAsync(harness, "ada", Password));

        var own = Assert.Single(await harness.ListUsersAsync()).PasswordHash;

        Assert.Equal(PasswordVerificationResult.Success, new PasswordHasher<IUser>().VerifyHashedPassword(null, own, Password));
        Assert.Equal(0, await CountAsync(harness));
        Assert.True(await CheckAsync(harness, "ada", Password));
    }

    [Fact]
    public async Task NoPassword_ComesAlong_UnlessSomebodyChoseSo_OrMoodleDoesNotCheckItItself()
    {
        await using var harness = await CreateAsync();

        await harness.CarryAsync(MoodleTables.Users, Person(Hash));
        await harness.CarryAsync(MoodleTables.Users, new StubRecordSource()
            .AddPerson("4", "bo", "bo@lab.test", ("auth", "ldap"), ("password", Hash))
            .AddPerson("5", "cy", "cy@lab.test", ("auth", "manual"), ("password", "not cached"))
            .AddPerson("6", "di", "di@lab.test", ("auth", "manual"), ("password", "5f4dcc3b5aa765d61d8327deb882cf99")), _keep);

        Assert.All(await harness.ListUsersAsync(), user => Assert.Null(user.PasswordHash));
    }

    [Fact]
    public async Task ALaterRun_BringsThePasswordThatWasChangedInMoodle_UntilThePersonSignedInHere()
    {
        await using var harness = await CreateAsync();

        await harness.CarryAsync(MoodleTables.Users, Person(Hash));
        Assert.Equal(["3:Updated"], await harness.CarryAsync(MoodleTables.Users, Person(Hash), _keep));
        Assert.Equal(["3:Unchanged"], await harness.CarryAsync(MoodleTables.Users, Person(Hash), _keep));
        Assert.Equal(["3:Updated"], await harness.CarryAsync(MoodleTables.Users, Person(NewHash), _keep));
        Assert.False(await CheckAsync(harness, "ada", Password));
        Assert.True(await CheckAsync(harness, "ada", NewPassword));

        Assert.Equal(["3:Unchanged"], await harness.CarryAsync(MoodleTables.Users, Person(Hash), _keep));
        Assert.False(await CheckAsync(harness, "ada", Password));
    }

    [Fact]
    public async Task SomebodyWithAUserHere_KeepsTheirOwnPassword()
    {
        await using var harness = await CreateAsync();

        await harness.AddUserAsync("u1", "ada.here", "ada@lab.test");
        Assert.Equal(["3:Matched"], await harness.CarryAsync(MoodleTables.Users, Person(Hash), _keep));
        Assert.False(await CheckAsync(harness, "ada.here", Password));
        Assert.True(await CheckAsync(harness, "ada.here", "Their-0wn-password!"));
    }

    [Fact]
    public async Task APasswordNobodyUsed_IsRefusedAndDeletedAfterNinetyDays()
    {
        await using var harness = await CreateAsync();

        await harness.CarryAsync(MoodleTables.Users, Person(Hash), _keep);
        harness.Clock.UtcNow = harness.Clock.UtcNow.AddDays(89);
        Assert.Equal(0, await ClearAsync(harness));

        harness.Clock.UtcNow = harness.Clock.UtcNow.AddDays(1);
        Assert.False(await CheckAsync(harness, "ada", Password));
        Assert.Equal(1, await ClearAsync(harness));
        Assert.Null(Assert.Single(await harness.ListUsersAsync()).PasswordHash);
        Assert.Equal(0, await CountAsync(harness));
    }

    [Fact]
    public async Task AHash_IsOfNoUse_ToAnotherUserOrSite()
    {
        await using var harness = await CreateAsync();
        await using var other = await CreateAsync();

        await harness.CarryAsync(MoodleTables.Users, Person(Hash), _keep);

        var carried = Assert.Single(await harness.ListUsersAsync());

        await harness.AddUserAsync("u2", "eve", "eve@lab.test");
        await harness.ChangeUserAsync("eve", user => user.PasswordHash = carried.PasswordHash);
        Assert.False(await CheckAsync(harness, "eve", Password));

        await other.AddUserAsync(carried.UserId, "ada", "ada@lab.test");
        await other.ChangeUserAsync("ada", user => user.PasswordHash = carried.PasswordHash);
        Assert.False(await CheckAsync(other, "ada", Password));

        // A site without the feature says that it is wrong, and does not fail.
        Assert.Equal(PasswordVerificationResult.Failed, new PasswordHasher<IUser>().VerifyHashedPassword(carried, carried.PasswordHash, Password));
    }

    [Fact]
    public async Task APepper_IsAddedToThePassword_AndGoesWithTheLastHash()
    {
        await using var harness = await CreateAsync();
        var sourceId = await harness.AddSourceAsync();

        await CarryFromAsync();
        Assert.False(await CheckAsync(harness, "ada", PepperedPassword));

        foreach (var pepper in new[] { "an older one", Pepper, Pepper })
        {
            Assert.True((await harness.RunAsync(services => services.GetRequiredService<MoodlePeppers>().AddAsync(sourceId, pepper, TestContext.Current.CancellationToken))).Succeeded);
        }

        var source = await harness.RunAsync(services => services.GetRequiredService<IMoodleSourceStore>().FindByIdAsync(sourceId, TestContext.Current.CancellationToken).AsTask());

        Assert.Equal(2, source.ProtectedPeppers.Count);
        Assert.DoesNotContain(source.ProtectedPeppers, text => text.Contains(Pepper, StringComparison.Ordinal));

        // The person was brought without the peppers, so the run sees that the password has to be written again.
        Assert.Equal(["3:Updated"], await CarryFromAsync());
        await harness.RunAsync(services => services.GetRequiredService<MoodlePeppers>().DeleteAsync(sourceId, TestContext.Current.CancellationToken));
        Assert.True(await CheckAsync(harness, "ada", PepperedPassword));

        Task<IReadOnlyList<string>> CarryFromAsync()
            => harness.RunAsync(services => MoodleCarrying.CarryAsync(services, MoodleTables.Users, Person(PepperedHash), _keep, sourceId: sourceId));
    }

    [Fact]
    public async Task TheLedger_HasNoHash()
    {
        await using var harness = await CreateAsync();

        await harness.CarryAsync(MoodleTables.Users, Person(Hash), _keep);

        var user = Assert.Single(await harness.ListUsersAsync());
        var entries = await harness.RunAsync(services => services.GetRequiredService<IImportLedger>().FindByTargetAsync(new(MoodleTargetKinds.User, user.UserId), TestContext.Current.CancellationToken));
        var without = await CreateAsync();

        await without.CarryAsync(MoodleTables.Users, Person(null));

        // The fingerprint of the person is the same with and without a password, so nothing can be worked out from it.
        var other = Assert.Single(await without.ListUsersAsync());
        var others = await without.RunAsync(services => services.GetRequiredService<IImportLedger>().FindByTargetAsync(new(MoodleTargetKinds.User, other.UserId), TestContext.Current.CancellationToken));

        Assert.Equal(Assert.Single(others).SourceHash, Assert.Single(entries).SourceHash);
        await without.DisposeAsync();
    }

    [Fact]
    public async Task TheQuestion_IsAskedOnlyWhenThereArePasswords()
    {
        await using var harness = await CreateAsync();
        var source = Person(Hash).AddPerson("4", "bo", "bo@lab.test", ("auth", "ldap"));

        var question = (await AskAsync(source)).Single(question => question.Key == MoodlePeopleAnswers.Password);

        Assert.Equal((1, MoodlePeopleAnswers.None), (question.Count, question.Suggestion));
        Assert.DoesNotContain(await AskAsync(Person(null)), question => question.Key == MoodlePeopleAnswers.Password);

        Task<IReadOnlyList<MoodleMappingQuestion>> AskAsync(IMoodleRecordSource source)
            => harness.RunAsync(services => services.GetServices<IMoodleMappingSection>().OfType<MoodlePeopleSection>().Single().GetQuestionsAsync(source, TestContext.Current.CancellationToken));
    }

    private static StubRecordSource Person(string hash)
        => new StubRecordSource().AddPerson("3", "ada", "ada@lab.test", ("auth", "manual"), ("password", hash));

    private static Task<MoodleMoveHarness> CreateAsync()
        => MoodlePeopleTestServices.CreateAsync(
            services =>
            {
                services.AddSingleton<ILegacyPasswordVerifier, BcryptPasswordVerifier>();
                services.AddSingleton<ILegacyPasswordVerifier, Sha512CryptPasswordVerifier>();
                services.AddScoped<LegacyPasswordService>();
                services.AddScoped<ILegacyPasswordService>(provider => provider.GetRequiredService<LegacyPasswordService>());
                ServiceDecorators.Decorate<IPasswordHasher<IUser>>(services, (provider, inner) => ActivatorUtilities.CreateInstance<LegacyPasswordHasher>(provider, inner));
            },
            createSchema: LegacyPasswordIndexSchema.CreateAsync,
            indexProviders: [new LegacyPasswordIndexProvider()]);

    private static Task<bool> CheckAsync(MoodleMoveHarness harness, string userName, string password)
        => harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<UserManager<IUser>>();

            return await manager.CheckPasswordAsync(await manager.FindByNameAsync(userName), password);
        });

    private static Task<int> CountAsync(MoodleMoveHarness harness)
        => harness.RunAsync(services => services.GetRequiredService<ILegacyPasswordService>().CountAsync(TestContext.Current.CancellationToken));

    private static Task<int> ClearAsync(MoodleMoveHarness harness)
        => harness.RunAsync(services => services.GetRequiredService<LegacyPasswordService>().ClearExpiredAsync(TestContext.Current.CancellationToken));
}
