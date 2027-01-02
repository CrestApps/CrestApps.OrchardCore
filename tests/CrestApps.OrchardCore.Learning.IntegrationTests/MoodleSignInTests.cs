using System.Net;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.People;
using CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Entities;
using OrchardCore.Settings;
using OrchardCore.Users;
using OrchardCore.Users.Models;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// People who were moved from Moodle sign in on the site's own login page, with the password they had.
/// </summary>
public sealed class MoodleSignInTests
{
    private const string Hash = "$6$saltstring$svn8UoSVapNtMuq1ukKS4tPQd8iKwSMHWjl/O817G3uBnIFNjnQJuesI68u4OTLiBFdcbYEdFCoEOfaS35inz1";
    private const string Password = "Hello world!";

    [Fact]
    public async Task ThePassword_OfMoodle_PassesTheLoginPage_WithItsLockoutAndSecondStep()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync(
            "moodle-sign-in",
            null,
            UsersConstants.Feature.LegacyPasswords,
            OrchardCoreFeatureIds.UsersResetPassword,
            OrchardCoreFeatureIds.Users2FAAuthenticatorApp);

        var people = new StubRecordSource()
            .AddPerson("3", "ada", "ada@lab.test", ("auth", "manual"), ("password", Hash))
            .AddPerson("4", "bo", "bo@lab.test", ("auth", "manual"), ("password", Hash))
            .AddPerson("5", "cy", "cy@lab.test", ("auth", "manual"), ("password", Hash));
        var outcomes = await site.RunAsync(services => MoodleCarrying.CarryAsync(
            services,
            MoodleTables.Users,
            people,
            new Dictionary<string, string> { [MoodlePeopleAnswers.Password] = MoodlePeopleAnswers.Keep },
            userId: site.AdminId));

        Assert.Equal(["3:Created", "4:Created", "5:Created"], outcomes);
        await ChangeAsync(site, "cy", async (users, user) =>
        {
            await users.ResetAuthenticatorKeyAsync(user);
            await users.SetTwoFactorEnabledAsync(user, true);
        });

        // Act and assert: the password works, and is the site's own from then on.
        var carried = (await FindAsync(site, "ada")).PasswordHash;

        Assert.Equal(HttpStatusCode.OK, (await SignInAsync(site, "ada", "hello world!")).Status);
        Assert.Equal(carried, (await FindAsync(site, "ada")).PasswordHash);
        Assert.Equal(HttpStatusCode.Redirect, (await SignInAsync(site, "ada", Password)).Status);

        var own = (await FindAsync(site, "ada")).PasswordHash;

        Assert.Equal(PasswordVerificationResult.Success, new PasswordHasher<IUser>().VerifyHashedPassword(null, own, Password));

        // Guessing locks the account as it does for everybody (Orchard Core does so one try after the maximum), and then the
        // right password does not help.
        var attempts = await site.RunAsync(services => Task.FromResult(services.GetRequiredService<UserManager<IUser>>().Options.Lockout.MaxFailedAccessAttempts));

        for (var attempt = 0; attempt <= attempts; attempt++)
        {
            Assert.Equal((HttpStatusCode.OK, null), await SignInAsync(site, "bo", "guess " + attempt));
        }

        Assert.Equal((HttpStatusCode.OK, null), await SignInAsync(site, "bo", Password));

        // Somebody with a second step is asked for it.
        var (status, location) = await SignInAsync(site, "cy", Password);

        Assert.Equal(HttpStatusCode.Redirect, status);
        Assert.Contains("TwoFactor", location, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheLinksOfAnInvitation_LeadToPagesThatAreThere_WithoutARequest()
    {
        // Arrange
        await using var site = await MoodleMoveSite.StartAsync("moodle-sign-in-links", null, UsersConstants.Feature.EmailCodeSignIn, OrchardCoreFeatureIds.UsersResetPassword);

        Assert.Equal([null, null, null], await GetLinksAsync());

        // Act
        await site.RunAsync(async services =>
        {
            var siteService = services.GetRequiredService<ISiteService>();
            var settings = await siteService.LoadSiteSettingsAsync();

            settings.BaseUrl = "https://new.test/school";
            settings.Put(new ResetPasswordSettings { AllowResetPassword = true });
            await siteService.UpdateSiteSettingsAsync(settings);

            return true;
        });

        // Assert
        using var client = await site.CreateClientAsync();

        // A background task finds the site at work, which it is after the first request.
        using var first = await client.GetAsync("/Login", TestContext.Current.CancellationToken);
        var links = await GetLinksAsync();

        Assert.All(links, Assert.NotNull);

        foreach (var link in links)
        {
            Assert.StartsWith("https://new.test/school/", link, StringComparison.Ordinal);

            using var page = await client.GetAsync(link["https://new.test/school".Length..], TestContext.Current.CancellationToken);

            Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        }

        Task<string[]> GetLinksAsync()
            => site.RunAsync(async services =>
            {
                var links = services.GetRequiredService<ISignInLinks>();

                return new[] { await links.GetSignInUrlAsync(), await links.GetPasswordResetUrlAsync(), await links.GetEmailCodeUrlAsync() };
            });
    }

    private static Task<User> FindAsync(MoodleMoveSite site, string userName)
        => site.RunAsync(async services => (User)await services.GetRequiredService<UserManager<IUser>>().FindByNameAsync(userName));

    private static Task<bool> ChangeAsync(MoodleMoveSite site, string userName, Func<UserManager<IUser>, IUser, Task> change)
        => site.RunAsync(async services =>
        {
            var users = services.GetRequiredService<UserManager<IUser>>();

            await change(users, await users.FindByNameAsync(userName));

            return true;
        });

    private static async Task<(HttpStatusCode Status, string Location)> SignInAsync(MoodleMoveSite site, string userName, string password)
    {
        using var client = await site.CreateClientAsync();
        var page = await client.GetStringAsync("/Login", TestContext.Current.CancellationToken);
        using var response = await client.PostAsync(
            "/Login",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["LoginForm.UserName"] = userName,
                ["LoginForm.Password"] = password,
                ["__RequestVerificationToken"] = LearningSiteFixture.Token(page),
            }),
            TestContext.Current.CancellationToken);

        return (response.StatusCode, response.Headers.Location?.ToString());
    }
}
