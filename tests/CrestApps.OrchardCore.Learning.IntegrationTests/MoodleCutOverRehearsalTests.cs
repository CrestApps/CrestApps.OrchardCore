using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.IntegrationTests;

/// <summary>
/// The cut-over of the User Manual, done on a Moodle of the lab that runs, with a stopwatch: Moodle closes, its last
/// package moves, its address leads to the new site, and then everything goes back. Runs when
/// <c>CRESTAPPS_TEST_MOODLE_LAB</c> names the container of a lab site that was exported before, such as
/// <c>moodle-lab-53-mariadb-moodle-1</c>.
/// </summary>
public sealed partial class MoodleCutOverRehearsalTests
{
    private const string MoodleHost = "moodle.lab.test";
    private const string Learner = "ada";

    private static readonly string _container = Environment.GetEnvironmentVariable("CRESTAPPS_TEST_MOODLE_LAB");

    private readonly ITestOutputHelper _output;
    private readonly Stopwatch _watch = new();

    public MoodleCutOverRehearsalTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ACutOver_AndTheWayBack()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(_container), "Set CRESTAPPS_TEST_MOODLE_LAB to the container of a Moodle lab site.");

        // Arrange: the new site, and an address that leads to Moodle.
        await using var site = await MoodleMoveSite.StartAsync("moodle-cut-over", [".txt"], MoodleConstants.AddressesFeature, CrestApps.OrchardCore.Skills.SkillsConstants.Features.IssuedCertificates);
        var moodle = new DnsEndPoint((await DockerAsync("inspect", "-f", "{{range .NetworkSettings.Networks}}{{.IPAddress}}{{end}}", _container)).Trim(), 80, AddressFamily.InterNetwork);
        var target = moodle;
        using var client = CreateClient(() => target);
        var folder = Directory.CreateTempSubdirectory("crestapps-cut-over-");

        Assert.Contains("logintoken", await client.GetStringAsync("login/index.php", Cancellation), StringComparison.Ordinal);

        try
        {
            // Act 1: Moodle closes, and its last package moves.
            await StepAsync("Moodle in maintenance mode", () => MoodleAsync("php", "admin/cli/maintenance.php", "--enable"));
            Assert.Equal(HttpStatusCode.ServiceUnavailable, (await client.GetAsync("login/index.php", Cancellation)).StatusCode);

            await StepAsync("Last package", async () =>
            {
                var output = "/tmp/cut-over-" + Guid.NewGuid().ToString("N");
                var settings = (await MoodleAsync("sh", "-c", "echo $MOODLE_LAB_DBTYPE $MOODLE_LAB_DBHOST $MOODLE_LAB_PREFIX")).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                await DockerAsync("exec", "-u", "www-data", "-e", "MOODLE_DB_PASSWORD=reader", _container, "/tmp/moodle-exporter", "--moodle", "/var/www/html",
                    "--db-type", settings[0], "--db-host", settings[1], "--db-prefix", settings[2], "--db-user", "moodle_reader", "--output", output, "--yes");
                await DockerAsync("cp", $"{_container}:{output}/.", folder.FullName);
            });

            var source = await StepAsync("Upload", () => site.AddPackageFromAsync(folder.FullName));
            await site.AnswerAsync(source, new Dictionary<string, string> { ["courses:publish"] = "visible" });
            var moved = await StepAsync("Run", () => site.MoveAsync(source, answerWith: MoodleMoveSite.Answer));
            var found = await StepAsync("Comparison", () => site.CompareAsync(source));

            Assert.DoesNotContain(moved, entry => entry.Outcome is ImportOutcome.Failed or ImportOutcome.Conflict);
            Assert.DoesNotContain(found, entry => entry.Outcome is ImportOutcome.Failed or ImportOutcome.Conflict);

            // Act 2: the address leads to the new site, and so do the links people kept.
            await StepAsync("Change of the address", () =>
            {
                target = new DnsEndPoint(site.BaseAddress.Host, site.BaseAddress.Port);

                return Task.CompletedTask;
            });

            var course = moved.First(entry => entry.SourceKind == MoodleTables.Courses && entry.Label == "Forklift basics");
            using var answer = await client.GetAsync($"course/view.php?id={course.SourceId}", Cancellation);
            Assert.Equal(HttpStatusCode.MovedPermanently, answer.StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(answer.Headers.Location, Cancellation)).StatusCode);
        }
        finally
        {
            // Act 3: the way back. Moodle is as it was, as the move only read it.
            await StepAsync("Way back", async () =>
            {
                target = moodle;
                await MoodleAsync("php", "admin/cli/maintenance.php", "--disable");
            });
            folder.Delete(recursive: true);
        }

        var token = LoginToken().Match(await client.GetStringAsync("login/index.php", Cancellation)).Groups[1].Value;
        using var signedIn = await client.PostAsync("login/index.php", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = Learner,
            ["password"] = $"Pass-word-{Learner}-1",
            ["logintoken"] = token,
        }), Cancellation);
        Assert.Equal(HttpStatusCode.RedirectMethod, signedIn.StatusCode);
        using var check = await client.GetAsync(signedIn.Headers.Location, Cancellation);
        Assert.Contains("Forklift basics", await client.GetStringAsync("course/view.php?id=2", Cancellation), StringComparison.Ordinal);
    }

    private static HttpClient CreateClient(Func<DnsEndPoint> getTarget)
        => new(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            PooledConnectionLifetime = TimeSpan.Zero,
            ConnectCallback = async (_, cancellationToken) =>
            {
                var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                await socket.ConnectAsync(getTarget(), cancellationToken);

                return new NetworkStream(socket, ownsSocket: true);
            },
        })
        {
            BaseAddress = new Uri($"http://{MoodleHost}/"),
        };

    private Task<string> StepAsync(string name, Func<Task> step)
        => StepAsync(name, async () =>
        {
            await step();

            return name;
        });

    private async Task<T> StepAsync<T>(string name, Func<Task<T>> step)
    {
        _watch.Restart();
        var result = await step();
        _output.WriteLine($"{name}: {_watch.Elapsed.TotalSeconds:0.0} s");

        return result;
    }

    private static Task<string> MoodleAsync(params string[] command)
        => DockerAsync(["exec", "-u", "www-data", _container, .. command]);

    private static async Task<string> DockerAsync(params string[] arguments)
    {
        using var process = Process.Start(new ProcessStartInfo("docker", arguments) { RedirectStandardOutput = true, RedirectStandardError = true });
        var output = process.StandardOutput.ReadToEndAsync(Cancellation);
        var error = process.StandardError.ReadToEndAsync(Cancellation);
        await process.WaitForExitAsync(Cancellation);

        Assert.True(process.ExitCode == 0, await error + await output);

        return await output;
    }

    [GeneratedRegex("""name="logintoken" value="([^"]+)""")]
    private static partial Regex LoginToken();
}
