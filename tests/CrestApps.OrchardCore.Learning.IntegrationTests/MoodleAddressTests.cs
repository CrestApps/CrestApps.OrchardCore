using System.Net;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The addresses a moved Moodle site had.
/// </summary>
public sealed partial class MoodleAddressTests
{
    private const int MaxRedirects = 6;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task OldAddresses_LeadToTheirNewPages_OrToAPageThatExplains()
    {
        // Arrange
        await using var site = await StartAsync();
        var source = await site.AddPackageAsync("5.3");
        await site.AnswerAsync(source, new Dictionary<string, string> { ["courses:publish"] = "visible" });
        var moved = await site.MoveAsync(source, answerWith: MoodleMoveSite.Answer);
        var published = await GetPublishedAsync(site, moved);
        using var visitor = await site.CreateClientAsync();
        using var admin = await site.CreateAdminClientAsync();
        var course = moved.First(entry => entry.SourceKind == MoodleTables.Courses && published.Contains(entry.Target.Id));
        var hidden = moved.First(entry => entry.SourceKind == MoodleTables.Courses && !entry.Target.IsEmpty && !published.Contains(entry.Target.Id));
        var activity = moved.First(entry => entry.SourceKind == MoodleTables.CourseModules && entry.GroupId == course.SourceId && entry.Target is { IsEmpty: false } target && target.Id != course.Target.Id);
        var left = moved.First(entry => entry.SourceKind == MoodleTables.CourseModules && published.Contains(CourseOf(entry)) && entry.Target.IsEmpty);
        var category = moved.First(entry => entry.SourceKind == MoodleTables.CourseCategories && !entry.Target.IsEmpty);

        // Act & assert: each kind leads to its page, for good.
        var page = await GetAsync(visitor, $"/course/view.php?id={course.SourceId}");
        Assert.Equal(HttpStatusCode.MovedPermanently, page.Status);
        Assert.StartsWith("/courses/", page.Location, StringComparison.Ordinal);
        Assert.Contains(WebUtility.HtmlEncode(course.Label), (await GetAsync(visitor, page.Location)).Html, StringComparison.Ordinal);
        Assert.Equal(page.Location, (await GetAsync(visitor, "/" + course.Aliases.First(alias => alias.StartsWith("context:", StringComparison.Ordinal)).Replace("context:", "pluginfile.php/", StringComparison.Ordinal) + "/course/summary/a.png")).Location);

        var player = $"/learning/courses/{course.Target.Id}/play/{activity.Target.Id}";
        Assert.Equal(player, (await GetAsync(visitor, $"/mod/quiz/view.php?id={activity.SourceId}")).Location);
        Assert.Equal($"/learning/catalog?category={category.Target.Id}", (await GetAsync(visitor, $"/course/index.php?categoryid={category.SourceId}")).Location);
        Assert.Equal("/Login", (await GetAsync(visitor, "/login/index.php")).Location, ignoreCase: true);
        Assert.Equal("/learning", (await GetAsync(visitor, "/my/")).Location);
        Assert.Equal("/", (await GetAsync(visitor, "/index.php")).Location);

        // An activity that was left behind leads to its course, and for its staff to what was kept of it.
        var explained = await GetAsync(admin, $"/mod/forum/view.php?id={left.SourceId}");
        Assert.Equal(HttpStatusCode.OK, explained.Status);
        Assert.Contains("Go to the course", explained.Html, StringComparison.Ordinal);

        // A hidden course says as much as one that never was, also by its activities.
        var inHidden = moved.First(entry => entry.SourceKind == MoodleTables.CourseModules && entry.GroupId == hidden.SourceId);
        foreach (var (there, never) in new[] { ($"/course/view.php?id={hidden.SourceId}", "/course/view.php?id=987654"), ($"/mod/page/view.php?id={inHidden.SourceId}", "/mod/page/view.php?id=987654") })
        {
            foreach (var client in new[] { visitor, admin })
            {
                var known = await GetAsync(client, there);
                var unknown = await GetAsync(client, never);

                Assert.Equal(HttpStatusCode.OK, known.Status);
                Assert.Equal(Normalize(unknown.Html), Normalize(known.Html));
            }
        }

        // What a browser or a proxy keeps must not tell the next visitor.
        Assert.True(page.IsPrivate);

        Assert.Equal(HttpStatusCode.NotFound, (await GetAsync(visitor, "/wp-login.php")).Status);

        string CourseOf(ImportLedgerEntry entry)
            => moved.FirstOrDefault(other => other.SourceKind == MoodleTables.Courses && other.SourceId == entry.GroupId)?.Target.Id ?? string.Empty;
    }

    [Fact]
    public async Task AThousandOldAddresses_NeverFail_AndNeverLeaveTheSite()
    {
        // Arrange
        await using var site = await StartAsync();
        var source = await site.AddPackageAsync("5.3");
        await site.AnswerAsync(source, new Dictionary<string, string> { ["courses:publish"] = "visible" });
        var moved = await site.MoveAsync(source, answerWith: MoodleMoveSite.Answer);
        using var visitor = await site.CreateClientAsync();
        using var admin = await site.CreateAdminClientAsync();
        Assert.DoesNotContain(moved, entry => entry.Outcome == ImportOutcome.Failed);
        var addresses = GetAddresses(moved).ToList();
        var pages = new Dictionary<string, HttpStatusCode>(StringComparer.Ordinal);
        var failed = new List<string>();

        // Act
        foreach (var client in new[] { visitor, admin })
        {
            pages.Clear();

            // The front page is for the site to make.
            pages["/"] = HttpStatusCode.OK;

            foreach (var address in addresses)
            {
                var path = address;
                var status = HttpStatusCode.Redirect;

                for (var turn = 0; turn < MaxRedirects && path is not null; turn++)
                {
                    // Many old addresses lead to one page.
                    if (pages.TryGetValue(path, out status))
                    {
                        break;
                    }

                    var answer = await GetAsync(client, path);
                    status = answer.Status;

                    if (answer.Location is null)
                    {
                        pages[path] = status;
                    }
                    else if (!answer.Location.StartsWith('/') || answer.Location.StartsWith("//", StringComparison.Ordinal))
                    {
                        failed.Add($"{address} leaves the site for {answer.Location}");
                    }

                    path = answer.Location;
                }

                if (status != HttpStatusCode.OK)
                {
                    failed.Add($"{address}: {status}");
                }
            }
        }

        // Assert
        Assert.True(addresses.Count >= 1000, $"{addresses.Count} addresses");
        Assert.Empty(failed);
    }

    private static Task<MoodleMoveSite> StartAsync()
        => MoodleMoveSite.StartAsync(
            "moodle-addresses",
            [".txt"],
            MoodleConstants.AddressesFeature,
            CrestApps.OrchardCore.Skills.SkillsConstants.Features.IssuedCertificates,
            CrestApps.OrchardCore.Users.UsersConstants.Feature.Account);

    // The pages people and search engines keep the addresses of, for every record of the site and for numbers in between.
    private static IEnumerable<string> GetAddresses(IReadOnlyList<ImportLedgerEntry> moved)
    {
        foreach (var id in Enumerable.Range(1, 60))
        {
            yield return $"/course/view.php?id={id}";
            yield return $"/course/section.php?id={id}";
            yield return $"/course/index.php?categoryid={id}";
            yield return $"/enrol/index.php?id={id}";
            yield return $"/user/profile.php?id={id}";
            yield return $"/user/view.php?id={id}&course=2";
            yield return $"/mod/page/view.php?id={id}";
            yield return $"/mod/quiz/view.php?q={id}";
            yield return $"/mod/quiz/review.php?attempt={id}&cmid={id}";
            yield return $"/mod/quiz/review.php?attempt={id}";
            yield return $"/mod/forum/discuss.php?d={id}";
            yield return $"/mod/forum/view.php?f={id}";
            yield return $"/mod/assign/view.php?id={id}&action=view";
            yield return $"/badges/badgeclass.php?id={id}";
            yield return $"/grade/report/user/index.php?id={id}";
            yield return $"/calendar/view.php?view=month&course={id}";
            yield return $"/file.php/{id}/rules.pdf";
        }

        foreach (var entry in moved.Where(entry => entry.Aliases is not null))
        {
            foreach (var alias in entry.Aliases.Where(alias => alias.StartsWith("context:", StringComparison.Ordinal)))
            {
                yield return $"/pluginfile.php/{alias["context:".Length..]}/mod_resource/content/1/Rules%20of%20the%20road.pdf";
            }
        }

        foreach (var address in new[]
        {
            "/index.php", "/my/", "/my/courses.php", "/course/", "/login/index.php", "/login/signup.php", "/login/forgot_password.php", "/login/logout.php?sesskey=a",
            "/user/profile.php", "/user/preferences.php", "/message/index.php", "/badges/mybadges.php", "/badges/badge.php?hash=0123456789abcdef", "/badges/badge.php",
            "/mod/customcert/verify_certificate.php?code=aBcDeFgHiJ", "/mod/customcert/my_certificates.php", "/admin/tool/certificate/index.php?code=1234567890AB",
            "/course/view.php?name=FL1", "/course/view.php?id=-1", "/course/view.php?id=99999999999999999999999", "/course/view.php?id=2%27--", "/course/view.php?id[]=2",
            "/mod/quiz/view.php?id=%00", "/login/index.php?returnUrl=https://elsewhere.example/", "/index.php?redirect=//elsewhere.example", "/pluginfile.php/",
        })
        {
            yield return address;
        }
    }

    private static async Task<(HttpStatusCode Status, string Location, string Html, bool IsPrivate)> GetAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Cancellation);
        var location = response.Headers.Location;

        return (
            response.StatusCode,
            location is { IsAbsoluteUri: true } && location.Authority == client.BaseAddress.Authority ? location.PathAndQuery : location?.ToString(),
            location is null ? await response.Content.ReadAsStringAsync(Cancellation) : null,
            response.Headers.CacheControl is { Private: true });
    }

    private static Task<HashSet<string>> GetPublishedAsync(MoodleMoveSite site, IReadOnlyList<ImportLedgerEntry> moved)
        => site.RunAsync(async services =>
        {
            var ids = moved.Where(entry => entry.SourceKind == MoodleTables.Courses && !entry.Target.IsEmpty).Select(entry => entry.Target.Id);

            return (await services.GetRequiredService<IContentManager>().GetAsync(ids, VersionOptions.Published)).Select(course => course.ContentItemId).ToHashSet(StringComparer.Ordinal);
        });

    // The address itself is in the link to sign in, and the form to sign out has a token.
    private static string Normalize(string html)
        => Changing().Replace(html, string.Empty);

    [GeneratedRegex("""(returnUrl=[^"&]*|value="[^"]*"|%3Fid%3D\d+|nonce="[^"]*")""", RegexOptions.IgnoreCase)]
    private static partial Regex Changing();
}
