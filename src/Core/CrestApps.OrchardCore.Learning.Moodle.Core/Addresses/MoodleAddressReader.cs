using System.Collections.Frozen;
using Microsoft.AspNetCore.Http;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Addresses;

/// <summary>
/// Reads what an address of a Moodle site leads to. It knows nothing of the records: a number in an address says nothing
/// about whether there is such a course.
/// </summary>
public static class MoodleAddressReader
{
    private const string PageExtension = ".php";
    private const int MaxIdLength = 19;
    private const int MaxNameLength = 255;

    // The pages at the top of a Moodle site.
    private static readonly FrozenSet<string> _pages = new[] { "index.php", "file.php", "pluginfile.php", "tokenpluginfile.php", "draftfile.php", "help.php" }
        .ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    // The folders with pages that people open. What only the Moodle app and its scripts ask for is no address of a page.
    private static readonly FrozenSet<string> _folders = new[]
    {
        "admin", "availability", "backup", "badges", "blocks", "blog", "calendar", "cohort", "comment", "competency", "completion", "contentbank", "course",
        "enrol", "grade", "group", "h5p", "local", "login", "message", "mnet", "mod", "my", "notes", "portfolio", "question", "rating",
        "report", "reportbuilder", "repository", "rss", "search", "tag", "user",
    }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    // Folders that open without naming a page.
    private static readonly FrozenSet<string> _openFolders = new[] { "course", "login", "my" }.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    // Pages of an activity where "id" is the activity. Elsewhere it may be a topic, an answer or a person.
    private static readonly FrozenSet<string> _activityPages = new[] { "view.php", "complete.php", "show_entries.php", "analysis.php", "report.php", "launch.php" }
        .ToFrozenSet(StringComparer.OrdinalIgnoreCase);

    // How the pages of each kind of activity name it by its number among its kind.
    private static readonly FrozenDictionary<string, string> _instanceParameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["assign"] = "a",
        ["bigbluebuttonbn"] = "bn",
        ["book"] = "b",
        ["data"] = "d",
        ["folder"] = "f",
        ["forum"] = "f",
        ["glossary"] = "g",
        ["h5pactivity"] = "a",
        ["lti"] = "l",
        ["page"] = "p",
        ["quiz"] = "q",
        ["resource"] = "r",
        ["scorm"] = "a",
        ["url"] = "u",
        ["workshop"] = "w",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Tells whether an address can be one of a Moodle site, wherever on the host that site was.
    /// </summary>
    /// <param name="path">The path of the address.</param>
    /// <returns><see langword="true"/> when it can.</returns>
    public static bool IsCandidate(string path)
    {
        var segments = Split(path);

        return segments.Length > 0 && Enumerable.Range(0, segments.Length).Any(index => IsPage(segments.AsSpan(index)));
    }

    /// <summary>
    /// Reads an address.
    /// </summary>
    /// <param name="path">The path below the address of the Moodle site.</param>
    /// <param name="query">The query of the address.</param>
    /// <returns>What it leads to, or <see langword="null"/> when it is no page of Moodle.</returns>
    public static MoodleAddress Read(string path, IQueryCollection query)
    {
        ArgumentNullException.ThrowIfNull(query);

        var segments = Split(path);

        if (!IsPage(segments))
        {
            return null;
        }

        var page = segments.FirstOrDefault(IsPageName)?.ToLowerInvariant();

        return segments[0].ToLowerInvariant() switch
        {
            "index.php" => new(MoodleAddressKind.Home),
            "file.php" => Course(segments.ElementAtOrDefault(1), MoodleAddressKind.File),
            "pluginfile.php" => File(segments.ElementAtOrDefault(1) ?? FirstSegment(query["file"])),
            "tokenpluginfile.php" => File(segments.ElementAtOrDefault(2) ?? FirstSegment(query["file"])),
            "draftfile.php" => new(MoodleAddressKind.File),
            "course" => ReadCourse(page, query),
            "enrol" => Course(First(query, "id", "courseid")),
            "mod" => ReadActivity(segments, page, query),
            "user" => ReadPerson(page, query),
            "login" => ReadSignIn(page),
            "my" => new(MoodleAddressKind.Learning),
            "badges" => ReadBadge(page, query),
            "grade" => First(query, "id", "courseid") is { } course ? Course(course) : new(MoodleAddressKind.Results),
            "admin" when segments.Contains("certificate", StringComparer.OrdinalIgnoreCase) => page == "my.php"
                ? new(MoodleAddressKind.Certificates)
                : new(MoodleAddressKind.Verification, Text(query["code"])),
            _ => First(query, "courseid", "course") is { } course ? Course(course) : new(MoodleAddressKind.Other),
        };
    }

    private static MoodleAddress ReadCourse(string page, IQueryCollection query)
        => page switch
        {
            "view.php" when Text(query["name"]) is { } name => new(MoodleAddressKind.Course, Alias: MoodleAddressNames.ShortName(name)),
            "view.php" when Text(query["idnumber"]) is { } number => new(MoodleAddressKind.Course, Alias: MoodleAddressNames.IdNumber(number)),
            "section.php" => new(MoodleAddressKind.Course, Alias: Number(query["id"]) is { } section ? MoodleAddressNames.Section(section) : null),
            "mod.php" or "modedit.php" when Number(query["update"]) is { } activity => new(MoodleAddressKind.Activity, activity),
            null or "index.php" or "search.php" or "management.php" => Number(query["categoryid"]) is { } category
                ? new(MoodleAddressKind.Category, category)
                : new(MoodleAddressKind.Catalog),
            _ => Course(First(query, "id", "courseid", "course")),
        };

    private static MoodleAddress ReadActivity(string[] segments, string page, IQueryCollection query)
    {
        var module = segments.Length > 2 ? segments[1].ToLowerInvariant() : null;

        if (module == "customcert" && page is "verify_certificate.php" or "my_certificates.php")
        {
            return page == "my_certificates.php" ? new(MoodleAddressKind.Certificates) : new(MoodleAddressKind.Verification, Text(query["code"]));
        }

        if (page == "index.php")
        {
            return Course(Number(query["id"]));
        }

        if (First(query, "cmid", "cm") is { } named)
        {
            return new(MoodleAddressKind.Activity, named);
        }

        if (_activityPages.Contains(page) && Number(query["id"]) is { } id)
        {
            return new(MoodleAddressKind.Activity, id);
        }

        return page == "view.php" && module is not null && _instanceParameters.TryGetValue(module, out var parameter) && Number(query[parameter]) is { } instance
            ? new(MoodleAddressKind.Activity, Alias: MoodleAddressNames.Instance(module, instance))
            : new(MoodleAddressKind.Activity);
    }

    private static MoodleAddress ReadPerson(string page, IQueryCollection query)
        => page switch
        {
            "index.php" => Course(Number(query["id"])),
            "view.php" or "profile.php" when Number(query["id"]) is { } person => new(MoodleAddressKind.Person, person),
            "pix.php" => new(MoodleAddressKind.File),
            _ => new(MoodleAddressKind.Account),
        };

    private static MoodleAddress ReadSignIn(string page)
        => new(page switch
        {
            "signup.php" => MoodleAddressKind.Register,
            "forgot_password.php" => MoodleAddressKind.ForgottenPassword,
            "logout.php" => MoodleAddressKind.Home,
            "change_password.php" => MoodleAddressKind.Account,
            _ => MoodleAddressKind.SignIn,
        });

    private static MoodleAddress ReadBadge(string page, IQueryCollection query)
        => page switch
        {
            "badge.php" => new(MoodleAddressKind.Verification, Text(query["hash"])),
            "assertion.php" => new(MoodleAddressKind.Verification, Text(query["b"])),
            "mybadges.php" => new(MoodleAddressKind.Certificates),
            "view.php" when Number(query["id"]) is { } course => Course(course),
            _ => new(MoodleAddressKind.Other),
        };

    private static MoodleAddress Course(string id, MoodleAddressKind kind = MoodleAddressKind.Course)
        => kind == MoodleAddressKind.File ? new(kind, Number(id)) : new(MoodleAddressKind.Course, Number(id));

    private static MoodleAddress File(string context)
        => new(MoodleAddressKind.File, Alias: Number(context) is { } id ? MoodleAddressNames.Context(id) : null);

    private static bool IsPage(ReadOnlySpan<string> segments)
    {
        if (segments.Length == 0)
        {
            return false;
        }

        if (_pages.Contains(segments[0]) || (segments.Length == 1 && _openFolders.Contains(segments[0])))
        {
            return true;
        }

        if (!_folders.Contains(segments[0]))
        {
            return false;
        }

        foreach (var segment in segments[1..])
        {
            if (IsPageName(segment))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsPageName(string segment)
        => segment.EndsWith(PageExtension, StringComparison.OrdinalIgnoreCase);

    private static string[] Split(string path)
        => path?.Split('/', StringSplitOptions.RemoveEmptyEntries) ?? [];

    private static string FirstSegment(string path)
        => Split(path).FirstOrDefault();

    private static string First(IQueryCollection query, params ReadOnlySpan<string> names)
    {
        foreach (var name in names)
        {
            if (Number(query[name]) is { } value)
            {
                return value;
            }
        }

        return null;
    }

    // Moodle's numbers start at 1. Anything else in their place finds nothing.
    private static string Number(string value)
        => value is { Length: > 0 and <= MaxIdLength } && value.All(char.IsAsciiDigit) ? value.TrimStart('0') is { Length: > 0 } number ? number : null : null;

    private static string Text(string value)
        => string.IsNullOrWhiteSpace(value) || value.Length > MaxNameLength ? null : value.Trim();
}
