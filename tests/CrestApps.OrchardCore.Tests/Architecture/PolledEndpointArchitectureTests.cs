using System.Reflection;
using System.Text.RegularExpressions;
using CrestApps.OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// Asserts that every endpoint a page calls on its own is marked <see cref="NotUserActivityAttribute"/>, so a page left
/// open never keeps a session alive past the session policy's idle limit.
/// </summary>
/// <remarks>
/// The test finds the scripts and views that repeat something without the person: a <c>setInterval</c>, a
/// <c>setTimeout</c> that starts itself again or waits in a loop, a SignalR connection (which polls when web sockets are
/// not available) and a page that refreshes itself. Each is listed below with how often it does so, and either the
/// actions, endpoint handlers and hubs it calls or the reason why it calls none that must be marked. A new timer, or one
/// more in a listed file, fails until someone says here what it calls.
/// <para>
/// It counts timers, not what they call. A request added inside a timer that is already listed isn't noticed, so whoever
/// adds one lists its endpoint here. Neither is a <c>setTimeout</c> that starts itself again through a second function or
/// a class method.
/// </para>
/// </remarks>
public sealed partial class PolledEndpointArchitectureTests
{
    private const string Prefix = "CrestApps.OrchardCore.";

    // The script or view (without the "CrestApps.OrchardCore." of its module), and what repeats in it.
    private static readonly Dictionary<string, PollingFile> _files = new(StringComparer.Ordinal)
    {
        // Scripts that call the server on their own.
        ["Calendars/Assets/js/calendar-reminders.js"] = Calls(1, "Calendars:Endpoints.CalendarReminderEndpoints.ListAsync"),
        ["ContactCenter/Assets/js/agent-workspace.js"] = Calls(2, "ContactCenter:Endpoints.AgentWorkspaceEndpoints.HandleStateAsync"),
        ["ContactCenter/Assets/js/contact-center-agent-bar.js"] = Calls(2, "ContactCenter:Endpoints.AgentWorkspaceEndpoints.HandleStateAsync"),
        ["ContactCenter/Assets/js/contact-center-realtime.js"] = Calls(2, "ContactCenter:Hubs.ContactCenterHub", "Resources:Endpoints.SessionEndpoints.HandleState"),
        ["ContactCenter/Assets/js/supervisor-dashboard.js"] = Calls(3, "ContactCenter:Endpoints.SupervisorDashboardEndpoints.HandleStateAsync", "ContactCenter:Endpoints.SupervisorDashboardEndpoints.HandleDispatchAsync"),
        ["ContactCenter/Views/NavigationItemText-contactCenterSharedVoicemail.Id.cshtml"] = Calls(1, "ContactCenter:Controllers.SharedVoicemailController.Count"),
        ["ContactCenter/Views/SupervisorDashboard/Index.cshtml"] = Calls(3, "ContactCenter:Endpoints.SupervisorDashboardEndpoints.HandleDialerAsync", "ContactCenter:Endpoints.SupervisorAICallsEndpoints.HandleListAsync", "ContactCenter:Endpoints.SupervisorAICallsEndpoints.HandleTranscriptAsync"),
        ["Dispatch/Assets/js/dispatch-board.js"] = Calls(3, "Dispatch:Controllers.DispatchBoardController.Data", "Dispatch:RealTime.DispatchHub"),

        // The same timer sends the technician's own commands (SyncAsync), only when they made some: those are activity.
        ["Dispatch/Assets/js/field-app.js"] = Calls(1, "Dispatch:Mobile.FieldEndpoints.PackAsync", "Dispatch:Mobile.FieldEndpoints.Token", "Dispatch:Mobile.FieldEndpoints.PingsAsync"),
        ["Omnichannel.Managements/Views/Activities/Complete.cshtml"] = Calls(1, "Omnichannel.Managements:Controllers.ActivitiesController.KeepAlive"),
        ["Omnichannel.Messaging/Assets/js/messaging-notifications.js"] = Calls(1, "Omnichannel.Messaging:Hubs.MessagingHub"),
        ["Omnichannel.Messaging/Assets/js/messaging-workspace.js"] = Calls(4, "Omnichannel.Messaging:Controllers.AdminController.InboxList", "Omnichannel.Messaging:Controllers.AdminController.ThreadMessages", "Omnichannel.Messaging:Hubs.MessagingHub"),
        ["Omnichannel.Messaging/Assets/js/shared/messaging-attention-badge.js"] = Calls(1, "Omnichannel.Messaging:Controllers.AdminController.Attention"),
        ["Reports/Assets/js/report-designer/designer-history.js"] = Calls(1, "Reports:Designer.RealTime.ReportsHub"),
        ["Resources/Assets/js/board.js"] = Calls(2, "Boards:Controllers.BoardsController.Data", "Tickets:RealTime.TicketBoardHub"),
        ["Resources/Assets/js/session/session-monitor.js"] = Calls(2, "Resources:Endpoints.SessionEndpoints.HandleState"),
        ["Telephony/Assets/js/soft-phone.js"] = Calls(13, "Telephony:Hubs.TelephonyHub", "ContactCenter:Endpoints.AgentSoftPhoneEndpoints.HandleRegistrationConfigAsync", "Resources:Endpoints.SessionEndpoints.HandleState"),
        ["Telephony/Assets/js/soft-phone/transfer-panel.js"] = Calls(1, "Telephony:Hubs.TelephonyHub"),
        ["TenantHierarchy/Views/ChildTenants/Index.cshtml"] = Calls(1, "TenantHierarchy:Controllers.ChildTenantsController.Status"),
        ["Tickets/Views/Tickets/Display.cshtml"] = Calls(1, "Tickets:Controllers.TicketsController.Presence"),
        ["Workforce.ContactCenter/Assets/js/adherence-board.js"] = Calls(1, "Workforce.ContactCenter:Controllers.AdherenceController.Rows"),

        // Calls that are the person's own activity, or that stop on their own.
        ["Checkout/Assets/js/checkout-payment.js"] = Exempt(2, "Asks for the payment the person just made, waiting longer when the server asks it to, and stops after a set number of tries."),
        ["Learning.Packages/Assets/js/learning-package-player.js"] = Exempt(2, "Sends what the learner did in the package, and nothing when they did nothing; the other timer only watches the package's window."),
        ["Learning/Assets/js/learning-player.js"] = Exempt(1, "Records the time a learner spends on the course item on screen, while the page is visible: reading or watching it is what the session is for."),
        ["Surveys/Assets/js/survey-runner.js"] = Exempt(3, "Counts down on the page and submits the person's answers once the time is up; the third timer waits before it sends the person's own request again when the server is busy."),
        ["Surveys/Views/SurveyRunner/Done.cshtml"] = Exempt(1, "Goes back to the kiosk's first page once; the first page doesn't refresh."),
        ["Workforce/Views/TimeClockKiosk/Index.cshtml"] = Exempt(2, "Goes back to the kiosk's first page once, which doesn't refresh; the other timer only shows the time."),

        // Timers that never call the server.
        ["AI.Chat.Interactions/Assets/js/profile-builder.js"] = Exempt(2, "Waits for the chat on the page to start, and refreshes once after the person's message was answered."),
        ["ContactCenter/Assets/js/contact-center-soft-phone.js"] = Exempt(2, "Tries a set number of times to find the phone on the page, which connects through the Telephony hub."),
        ["ContactCenter/Assets/js/contact-center-supervisor-phone.js"] = Exempt(1, "Tries a set number of times to find the phone on the page."),
        ["ContactCenter/Assets/js/shared/offer-actions.js"] = Exempt(1, "Times out the accepting of an offer."),
        ["Learning.Packages/Assets/js/package-runtime-queue.js"] = Exempt(1, "Waits between two tries of a call the content made."),
        ["Reports/Assets/js/report-designer/designer-app.js"] = Exempt(1, "Shows how long the preview has been running."),
        ["Taxation/Views/TaxFormFieldList.Edit.cshtml"] = Exempt(1, "Checks what the person typed, once they stop typing."),
        ["Telephony/Assets/js/soft-phone/answer-state.js"] = Exempt(1, "Times out a step of answering a call."),
        ["Telephony/Assets/js/soft-phone/level-probe.js"] = Exempt(1, "Measures the microphone's level in the browser."),
        ["Telephony/Assets/js/soft-phone/send-audio.js"] = Exempt(1, "Measures the audio sent in the browser."),
        ["Telephony/Assets/js/soft-phone/voice-isolation.js"] = Exempt(3, "Measures the microphone's level in the browser, and times out loading a model."),
        ["Workforce/Views/MyWork/Index.cshtml"] = Exempt(1, "Counts the time worked on the page."),
    };

    [Fact]
    public void EveryRepeatingScriptOrView_IsListedWithWhatItCalls()
    {
        // Arrange
        var expected = _files.Select(pair => $"{pair.Key}: {pair.Value.Repeats}");

        // Act
        var actual = FindRepeatingFiles().Select(file => $"{file.Path}: {file.Repeats}");

        // Assert
        var unlisted = actual.Except(expected, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var gone = expected.Except(actual, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

        Assert.True(
            unlisted.Length == 0 && gone.Length == 0,
            "A page that repeats a request on its own must not count as the person's activity. Put [NotUserActivity] on every action, endpoint handler and hub the script calls on a timer, then list the file here with what it calls, or with why it calls nothing that must be marked."
            + $"{Environment.NewLine}Found: {string.Join(", ", unlisted)}{Environment.NewLine}Listed: {string.Join(", ", gone)}");
    }

    [Fact]
    public void EveryPolledEndpoint_IsMarkedNotUserActivity()
    {
        // Arrange
        var endpoints = _files.Values.SelectMany(file => file.Endpoints).Distinct(StringComparer.Ordinal);

        // Act
        var unmarked = endpoints
            .Where(endpoint => FindMember(endpoint).GetCustomAttribute<NotUserActivityAttribute>(inherit: true) is null)
            .Order(StringComparer.Ordinal)
            .ToArray();

        // Assert
        Assert.Empty(unmarked);
    }

    [Fact]
    public void EveryHub_IsMarkedNotUserActivity()
    {
        // Arrange: a hub's connection polls when web sockets are not available, and connects again on its own.
        var hubs = EnumerateSources("*.cs")
            .SelectMany(file => MapHub().Matches(File.ReadAllText(file)).Select(match => match.Groups[1].Value))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        var types = Directory.EnumerateFiles(AppContext.BaseDirectory, Prefix + "*.dll")
            .Where(path => !Path.GetFileName(path).Contains("Tests", StringComparison.Ordinal))
            .Select(path => Assembly.Load(Path.GetFileNameWithoutExtension(path)))
            .SelectMany(GetLoadableTypes)
            .Where(type => typeof(Microsoft.AspNetCore.SignalR.Hub).IsAssignableFrom(type))
            .ToLookup(type => type.Name, StringComparer.Ordinal);

        // Act
        var missing = hubs.Where(hub => !types.Contains(hub)).ToArray();
        var unmarked = hubs
            .SelectMany(hub => types[hub])
            .Where(type => type.GetCustomAttribute<NotUserActivityAttribute>(inherit: true) is null)
            .Select(type => type.FullName)
            .Order(StringComparer.Ordinal)
            .ToArray();

        // Assert
        Assert.NotEmpty(hubs);
        Assert.Empty(missing);
        Assert.Empty(unmarked);
    }

    [Theory]
    [InlineData("setInterval(load, 1000);", 1)]
    [InlineData("const poll = async () => { await load(); window.setTimeout(poll, 3000); };", 1)]
    [InlineData("function next() { timer = setTimeout(function () { load().then(next); }, 1500); }", 1)]
    [InlineData("while (true) { await new Promise(function (resolve) { setTimeout(resolve, 1000); }); }", 1)]
    [InlineData("new signalR.HubConnectionBuilder().withUrl(url).build();", 1)]
    [InlineData("<meta http-equiv=\"refresh\" content=\"30\" />", 1)]
    [InlineData("const soon = () => { clearTimeout(timer); timer = setTimeout(load, 300); };", 0)]
    [InlineData("button.addEventListener('click', () => fetch(url));", 0)]
    public void CountRepeats_FindsWhatRunsWithoutThePerson(string source, int expected)
        => Assert.Equal(expected, CountRepeats(source));

    private static PollingFile Calls(int repeats, params string[] endpoints) => new(repeats, endpoints, null);

    private static PollingFile Exempt(int repeats, string reason) => new(repeats, [], reason);

    // "Module:Namespace.Type.Method" for an action or an endpoint handler, "Module:Namespace.Type" for a hub.
    private static MemberInfo FindMember(string endpoint)
    {
        var parts = endpoint.Split(':');
        var assembly = Assembly.Load(Prefix + parts[0]);
        var name = $"{Prefix}{parts[0]}.{parts[1]}";

        if (assembly.GetType(name) is { } type)
        {
            return type;
        }

        var dot = name.LastIndexOf('.');
        var methods = assembly.GetType(name[..dot], throwOnError: true)
            .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(method => method.Name == name[(dot + 1)..])
            .ToArray();

        return Assert.Single(methods);
    }

    private static IEnumerable<(string Path, int Repeats)> FindRepeatingFiles()
    {
        foreach (var file in EnumerateSources("*.js").Concat(EnumerateSources("*.cshtml")))
        {
            var repeats = CountRepeats(File.ReadAllText(file));

            if (repeats > 0)
            {
                var path = Path.GetRelativePath(ModulesRoot, file).Replace('\\', '/');

                yield return (path.StartsWith(Prefix, StringComparison.Ordinal) ? path[Prefix.Length..] : path, repeats);
            }
        }
    }

    private static int CountRepeats(string source)
        => Interval().Count(source) + Connection().Count(source) + PageRefresh().Count(source) + Pause().Count(source) + CountRestarts(source);

    // The setTimeout calls that start the function they are in again.
    private static int CountRestarts(string source)
    {
        var restarts = new HashSet<int>();

        foreach (Match declaration in FunctionDeclaration().Matches(source))
        {
            var name = declaration.Groups[1].Success ? declaration.Groups[1].Value : declaration.Groups[2].Value;
            var bodyStart = source.IndexOf('{', declaration.Index + declaration.Length - 1);

            if (bodyStart < 0)
            {
                continue;
            }

            var bodyEnd = FindClose(source, bodyStart, '{', '}');

            foreach (Match timeout in Timeout().Matches(source[bodyStart..bodyEnd]))
            {
                var argumentsStart = bodyStart + timeout.Index + timeout.Length - 1;
                var arguments = source[argumentsStart..FindClose(source, argumentsStart, '(', ')')];

                if (Regex.IsMatch(arguments, $@"\b{Regex.Escape(name)}\b"))
                {
                    restarts.Add(argumentsStart);
                }
            }
        }

        return restarts.Count;
    }

    private static int FindClose(string source, int start, char open, char close)
    {
        var depth = 0;

        for (var index = start; index < source.Length; index++)
        {
            if (source[index] == open)
            {
                depth++;
            }
            else if (source[index] == close && --depth == 0)
            {
                return index;
            }
        }

        return source.Length;
    }

    private static Type[] GetLoadableTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return [.. exception.Types.Where(type => type is not null)];
        }
    }

    // wwwroot holds the built copies of the scripts under Assets.
    private static IEnumerable<string> EnumerateSources(string pattern)
        => SourceTreeFiles.Enumerate(
            ModulesRoot,
            pattern,
            directory => SourceTreeFiles.IsBuildOutputDirectory(directory) || Path.GetFileName(directory) is "wwwroot" or "node_modules");

    private static string ModulesRoot { get; } = FindModulesRoot();

    private static string FindModulesRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var modules = Path.Combine(directory.FullName, "src", "Modules");

            if (Directory.Exists(modules))
            {
                return modules;
            }
        }

        throw new DirectoryNotFoundException("Could not find 'src/Modules' above the test output.");
    }

    private sealed record PollingFile(int Repeats, string[] Endpoints, string Reason);

    [GeneratedRegex(@"\bsetInterval\(")]
    private static partial Regex Interval();

    [GeneratedRegex(@"\bsetTimeout\(")]
    private static partial Regex Timeout();

    [GeneratedRegex(@"new Promise\([^;]{0,80}?setTimeout\(")]
    private static partial Regex Pause();

    [GeneratedRegex("HubConnectionBuilder\\(")]
    private static partial Regex Connection();

    [GeneratedRegex("http-equiv=\"refresh\"")]
    private static partial Regex PageRefresh();

    [GeneratedRegex(@"\bMapHub<(\w+)>")]
    private static partial Regex MapHub();

    [GeneratedRegex(@"\bfunction\s+(\w+)\s*\(|\b(?:const|let|var)\s+(\w+)\s*=\s*(?:async\s+)?(?:function\s*\w*\s*\(|\([^()]*\)\s*=>\s*\{|\w+\s*=>\s*\{)")]
    private static partial Regex FunctionDeclaration();
}
