using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using CrestApps.OrchardCore.Archives;

namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// Reads a Moodle course backup (<c>.mbz</c>): a zip archive, or a gzip-compressed tar archive as newer Moodle versions
/// write, with <c>moodle_backup.xml</c>, <c>course/</c>, <c>sections/</c>, <c>activities/</c>, <c>questions.xml</c>,
/// <c>files.xml</c> and the files under <c>files/</c> named by their content hash. The archive is extracted by the safe
/// archive rules of learning packages (no absolute path, no <c>..</c>, no link, no duplicate, entry and size limits) and
/// every XML file is read with DTDs prohibited, no resolver and a size limit. Values Moodle writes as
/// <c>$@NULL@$</c> are read as missing. An enrolment password is never read, only whether there is one.
/// </summary>
public static class MoodleBackupReader
{
    /// <summary>
    /// How Moodle writes a missing value.
    /// </summary>
    public const string NullValue = "$@NULL@$";

    /// <summary>
    /// Extracts a backup into an empty folder and reads it. On a refusal the caller deletes the folder; nothing outside
    /// it was written.
    /// </summary>
    /// <param name="archive">The backup, readable and seekable.</param>
    /// <param name="folder">The empty folder to extract into.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The backup, or why it was refused.</returns>
    public static Task<MoodleBackupReadResult> ExtractAndReadAsync(Stream archive, string folder, MoodleBackupLimits limits, CancellationToken cancellationToken = default)
        => Task.FromResult(ExtractAndRead(archive, folder, limits, cancellationToken));

    /// <summary>
    /// Extracts a backup into an empty folder and reads it, synchronously, as a ContentTransfer file reader reads. On a
    /// refusal the caller deletes the folder; nothing outside it was written.
    /// </summary>
    /// <param name="archive">The backup, readable and seekable.</param>
    /// <param name="folder">The empty folder to extract into.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The backup, or why it was refused.</returns>
    public static MoodleBackupReadResult ExtractAndRead(Stream archive, string folder, MoodleBackupLimits limits, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(limits);

        if (MoodleBackupArchive.Extract(archive, folder, limits, cancellationToken) is { } failure)
        {
            return failure;
        }

        return Read(folder, limits);
    }

    /// <summary>
    /// Reads a backup that was extracted into a folder.
    /// </summary>
    /// <param name="folder">The folder.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The backup, or why it was refused.</returns>
    public static MoodleBackupReadResult Read(string folder, MoodleBackupLimits limits)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(limits);

        var reader = new Reader(Path.GetFullPath(folder), limits);

        return reader.Read();
    }

    /// <summary>
    /// Reads a Moodle value: <see langword="null"/> for a missing element or <see cref="NullValue"/>.
    /// </summary>
    /// <param name="element">The element whose child to read.</param>
    /// <param name="name">The child's name.</param>
    /// <returns>The value.</returns>
    public static string Value(XElement element, string name)
    {
        var value = element?.Element(name)?.Value;

        return value == NullValue ? null : value;
    }

    private static MoodleBackupReadResult Fail(string error, string detail = null)
        => new() { Error = error, ErrorDetail = detail };

    private sealed class Reader
    {
        private readonly string _folder;
        private readonly MoodleBackupLimits _limits;

        public Reader(string folder, MoodleBackupLimits limits)
        {
            _folder = folder;
            _limits = limits;
        }

        public MoodleBackupReadResult Read()
        {
            if (!File.Exists(Path.Combine(_folder, "moodle_backup.xml")))
            {
                return Fail(MoodleBackupErrors.NoBackupFile);
            }

            if (Load("moodle_backup.xml") is not { } backupXml)
            {
                return Fail(MoodleBackupErrors.InvalidXml, "moodle_backup.xml");
            }

            var information = backupXml.Element("information");
            var type = information?.Element("details")?.Elements("detail").Select(detail => Value(detail, "type")).FirstOrDefault();

            if (information is null || !string.Equals(type, "course", StringComparison.Ordinal))
            {
                return Fail(MoodleBackupErrors.NotACourse, type);
            }

            var backup = new MoodleBackup
            {
                Folder = _folder,
                Name = Value(information, "name"),
                WwwRoot = Value(information, "original_wwwroot"),
                Release = Value(information, "moodle_release"),
            };

            backup.SiteKey = SiteKey(Value(information, "original_site_identifier_hash") ?? backup.WwwRoot ?? "moodle");

            var failure = ReadCourse(backup, information)
                ?? ReadFiles(backup)
                ?? ReadQuestions(backup)
                ?? ReadSections(backup, information)
                ?? ReadActivities(backup, information);

            return failure ?? new MoodleBackupReadResult { Backup = backup };
        }

        private MoodleBackupReadResult ReadCourse(MoodleBackup backup, XElement information)
        {
            var directory = information.Element("contents")?.Element("course")?.Element("directory")?.Value ?? "course";
            var coursePath = Combine(directory, "course.xml");

            if (coursePath is null || Load(coursePath) is not { } root)
            {
                return Fail(MoodleBackupErrors.InvalidXml, coursePath ?? directory);
            }

            var category = root.Element("category");
            var course = new MoodleCourse
            {
                Id = root.Attribute("id")?.Value ?? Value(information, "original_course_id"),
                ContextId = root.Attribute("contextid")?.Value ?? Value(information, "original_course_contextid"),
                FullName = Value(root, "fullname") ?? Value(information, "original_course_fullname"),
                ShortName = Value(root, "shortname") ?? Value(information, "original_course_shortname"),
                IdNumber = Value(root, "idnumber"),
                Summary = Value(root, "summary"),
                Format = Value(root, "format"),
                StartUtc = Time(Value(root, "startdate")),
                EndUtc = Time(Value(root, "enddate")),
                Visible = Value(root, "visible") != "0",
                EnableCompletion = Value(root, "enablecompletion") == "1",
                CategoryId = category?.Attribute("id")?.Value,
                CategoryName = Value(category, "name"),
            };

            backup.Course = course;

            if (Combine(directory, "enrolments.xml") is { } enrolmentsPath && File.Exists(Path.Combine(_folder, enrolmentsPath)))
            {
                if (Load(enrolmentsPath) is not { } enrolments)
                {
                    return Fail(MoodleBackupErrors.InvalidXml, enrolmentsPath);
                }

                foreach (var enrol in enrolments.Element("enrols")?.Elements("enrol") ?? [])
                {
                    course.Enrolments.Add(new MoodleEnrolment
                    {
                        Method = Value(enrol, "enrol"),
                        Enabled = Value(enrol, "status") == "0",
                        // Only whether there is a key; its value is never kept.
                        HasPassword = !string.IsNullOrEmpty(Value(enrol, "password")),
                        EnrolPeriodSeconds = Long(Value(enrol, "enrolperiod")),
                        AllowsNewEnrolments = Value(enrol, "enrol") != "self" || Value(enrol, "customint6") != "0",
                        Name = Value(enrol, "name"),
                        CohortId = Value(enrol, "enrol") == "cohort" ? Value(enrol, "customint1") : null,
                        CohortIdNumber = Value(enrol, "cohortidnumber"),
                        CohortName = Value(enrol, "cohortname"),
                    });
                }
            }

            if (ReadCompletion(course, directory) is { } completionFailure)
            {
                return completionFailure;
            }

            if (File.Exists(Path.Combine(_folder, "gradebook.xml")))
            {
                if (Load("gradebook.xml") is not { } gradebook)
                {
                    return Fail(MoodleBackupErrors.InvalidXml, "gradebook.xml");
                }

                course.GradeMax = gradebook.Element("grade_items")?.Elements("grade_item")
                    .Where(item => Value(item, "itemtype") == "course")
                    .Select(item => Decimal(Value(item, "grademax")))
                    .FirstOrDefault();
            }

            return null;
        }

        // Moodle writes the course completion at the root of the backup. It leaves the file out when completion is off, and
        // also when an activity was left out of the backup, so its absence does not mean that the course has no criteria.
        private MoodleBackupReadResult ReadCompletion(MoodleCourse course, string directory)
        {
            var path = new[] { "completion.xml", Combine(directory, "completion.xml") }
                .FirstOrDefault(candidate => candidate is not null && File.Exists(Path.Combine(_folder, candidate)));

            if (path is null)
            {
                course.CompletionCriteriaMissing = course.EnableCompletion;

                return null;
            }

            if (Load(path) is not { } completion)
            {
                return Fail(MoodleBackupErrors.InvalidXml, path);
            }

            foreach (var criterion in completion.Elements("course_completion_criteria"))
            {
                course.CompletionCriteria.Add(new MoodleCompletionCriterion
                {
                    Type = (int)Long(Value(criterion, "criteriatype")),
                    ModuleId = Value(criterion, "moduleinstance"),
                    GradePass = Decimal(Value(criterion, "gradepass")),
                    RoleShortName = Value(criterion, "roleshortname"),
                });
            }

            course.CompletionAny = completion.Elements("course_completion_aggr_methd")
                .Any(method => Value(method, "criteriatype") is null && Value(method, "method") == "2");

            return null;
        }

        private MoodleBackupReadResult ReadFiles(MoodleBackup backup)
        {
            if (!File.Exists(Path.Combine(_folder, "files.xml")))
            {
                return null;
            }

            if (Load("files.xml") is not { } files)
            {
                return Fail(MoodleBackupErrors.InvalidXml, "files.xml");
            }

            foreach (var file in files.Elements("file"))
            {
                var id = file.Attribute("id")?.Value;
                var name = Value(file, "filename");

                // A folder of a file area is kept as a file named ".".
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name) || name == ".")
                {
                    continue;
                }

                backup.Files[id] = new MoodleFile
                {
                    Id = id,
                    ContentHash = Value(file, "contenthash"),
                    ContextId = Value(file, "contextid"),
                    Component = Value(file, "component"),
                    FileArea = Value(file, "filearea"),
                    FilePath = Value(file, "filepath"),
                    ItemId = Value(file, "itemid"),
                    FileName = name,
                    FileSize = Long(Value(file, "filesize")),
                    MimeType = Value(file, "mimetype"),
                    SortOrder = (int)Long(Value(file, "sortorder")),
                };
            }

            return null;
        }

        private MoodleBackupReadResult ReadQuestions(MoodleBackup backup)
        {
            if (!File.Exists(Path.Combine(_folder, "questions.xml")))
            {
                return null;
            }

            if (Load("questions.xml") is not { } categories)
            {
                return Fail(MoodleBackupErrors.InvalidXml, "questions.xml");
            }

            foreach (var element in categories.Elements("question_category"))
            {
                var category = new MoodleQuestionCategory
                {
                    Id = element.Attribute("id")?.Value,
                    Name = Value(element, "name"),
                    ParentId = Value(element, "parent"),
                };

                // Moodle 4 keeps the versions of each question bank entry; Moodle 3 keeps the questions themselves.
                if (element.Element("question_bank_entries") is { } entries)
                {
                    foreach (var entry in entries.Elements("question_bank_entry"))
                    {
                        var versions = entry.Descendants("question_versions").ToList();
                        var latest = versions
                            .Where(version => Value(version, "status") != "draft")
                            .OrderByDescending(version => Long(Value(version, "version")))
                            .FirstOrDefault()
                            ?? versions.OrderByDescending(version => Long(Value(version, "version"))).FirstOrDefault();

                        if (latest?.Element("questions")?.Element("question") is { } question)
                        {
                            category.Questions.Add(Question(question, entry.Attribute("id")?.Value, category.Id));
                        }
                    }
                }
                else
                {
                    foreach (var question in element.Element("questions")?.Elements("question") ?? [])
                    {
                        category.Questions.Add(Question(question, question.Attribute("id")?.Value, category.Id));
                    }
                }

                backup.QuestionCategories.Add(category);
            }

            return null;
        }

        private static MoodleQuestion Question(XElement element, string bankEntryId, string categoryId)
        {
            var type = Value(element, "qtype");
            var question = new MoodleQuestion
            {
                Id = element.Attribute("id")?.Value,
                BankEntryId = bankEntryId,
                CategoryId = categoryId,
                Name = Value(element, "name"),
                Type = type,
                Text = Value(element, "questiontext"),
                GeneralFeedback = Value(element, "generalfeedback"),
                DefaultMark = Decimal(Value(element, "defaultmark")) ?? 1,
            };

            var plugin = element.Element($"plugin_qtype_{type}_question");

            if (plugin is null)
            {
                return question;
            }

            foreach (var answer in plugin.Element("answers")?.Elements("answer") ?? [])
            {
                question.Answers.Add(new MoodleAnswer
                {
                    Id = answer.Attribute("id")?.Value,
                    Text = Value(answer, "answertext"),
                    Fraction = Decimal(Value(answer, "fraction")) ?? 0,
                    Feedback = Value(answer, "feedback"),
                });
            }

            foreach (var match in plugin.Element("matches")?.Elements("match") ?? [])
            {
                question.Matches.Add((Value(match, "questiontext"), Value(match, "answertext")));
            }

            foreach (var record in plugin.Element("numerical_records")?.Elements("numerical_record") ?? [])
            {
                if (Value(record, "answer") is { } answerId && Decimal(Value(record, "tolerance")) is { } tolerance)
                {
                    question.Tolerances[answerId] = tolerance;
                }
            }

            // The type's own options: <multichoice>, <truefalse>, <shortanswer>, <essay>, <matchoptions>, <ddwtos>...
            foreach (var options in plugin.Elements().Where(child => child.Name.LocalName is not ("answers" or "matches" or "numerical_records") && child.HasElements))
            {
                foreach (var option in options.Elements().Where(child => !child.HasElements))
                {
                    if (option.Value != NullValue)
                    {
                        question.Options[option.Name.LocalName] = option.Value;
                    }
                }
            }

            return question;
        }

        private MoodleBackupReadResult ReadSections(MoodleBackup backup, XElement information)
        {
            foreach (var entry in information.Element("contents")?.Element("sections")?.Elements("section") ?? [])
            {
                var id = Value(entry, "sectionid");
                var directory = Value(entry, "directory") ?? $"sections/section_{id}";
                var path = Combine(directory, "section.xml");

                if (path is null || Load(path) is not { } root)
                {
                    return Fail(MoodleBackupErrors.InvalidXml, path ?? directory);
                }

                backup.Sections.Add(new MoodleSection
                {
                    Id = root.Attribute("id")?.Value ?? id,
                    Number = (int)Long(Value(root, "number")),
                    Name = Value(root, "name"),
                    Summary = Value(root, "summary"),
                    Visible = Value(root, "visible") != "0",
                    SubsectionId = Value(root, "component") == "mod_subsection" ? Value(root, "itemid") : null,
                    Sequence = [.. (Value(root, "sequence") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)],
                });
            }

            backup.Sections = [.. backup.Sections.OrderBy(section => section.Number)];

            return null;
        }

        private MoodleBackupReadResult ReadActivities(MoodleBackup backup, XElement information)
        {
            var activities = new List<MoodleActivity>();

            foreach (var entry in information.Element("contents")?.Element("activities")?.Elements("activity") ?? [])
            {
                var moduleName = Value(entry, "modulename");
                var moduleId = Value(entry, "moduleid");

                // A module name names a file of the backup, so only letters, digits and underscores are taken.
                if (string.IsNullOrEmpty(moduleName) || string.IsNullOrEmpty(moduleId) || !moduleName.All(character => char.IsAsciiLetterLower(character) || char.IsAsciiDigit(character) || character == '_'))
                {
                    continue;
                }

                var directory = Value(entry, "directory") ?? $"activities/{moduleName}_{moduleId}";
                var activity = new MoodleActivity
                {
                    ModuleId = moduleId,
                    ModuleName = moduleName,
                    SectionId = Value(entry, "sectionid"),
                    Name = Value(entry, "title"),
                };

                var failure = ReadModule(activity, directory)
                    ?? ReadSettings(activity, directory)
                    ?? ReadFileReferences(backup, activity, directory)
                    ?? ReadGradeItem(activity, directory);

                if (failure is not null)
                {
                    return failure;
                }

                activities.Add(activity);
            }

            PlaceSubsections(backup, activities);
            backup.Activities = InOrder(backup, activities);

            return null;
        }

        private MoodleBackupReadResult ReadModule(MoodleActivity activity, string directory)
        {
            if (Find(directory, "module.xml") is not { } path)
            {
                return null;
            }

            if (Load(path) is not { } module)
            {
                return Fail(MoodleBackupErrors.InvalidXml, path);
            }

            activity.SectionId = Value(module, "sectionid") ?? activity.SectionId;
            activity.Visible = Value(module, "visible") != "0";
            activity.Completion = (int)Long(Value(module, "completion"));
            activity.CompletionView = Value(module, "completionview") == "1";
            activity.CompletionUseGrade = Value(module, "completiongradeitemnumber") is not null;
            activity.CompletionPassGrade = Value(module, "completionpassgrade") == "1";
            activity.Availability = Value(module, "availability");

            return null;
        }

        private MoodleBackupReadResult ReadSettings(MoodleActivity activity, string directory)
        {
            if (Find(directory, activity.ModuleName + ".xml") is not { } path)
            {
                return null;
            }

            // The marks of an assignment and the votes of a choice have names that mean something else in other files.
            if (Load(path, activity.ModuleName switch { "assign" => "grades", "choice" => "answers", _ => null }) is not { } root)
            {
                return Fail(MoodleBackupErrors.InvalidXml, path);
            }

            activity.InstanceId = root.Attribute("id")?.Value;
            activity.ContextId = root.Attribute("contextid")?.Value;

            if (root.Element(activity.ModuleName) is not { } settings)
            {
                return null;
            }

            foreach (var setting in settings.Elements().Where(child => !child.HasElements && child.Value != NullValue))
            {
                activity.Settings[setting.Name.LocalName] = setting.Value;
            }

            activity.Name = Value(settings, "name") ?? activity.Name;
            ReadRecords(activity, settings);

            if (activity.ModuleName == "quiz")
            {
                MoodleQuizSlots.Read(activity, settings);
            }

            return null;
        }

        // Repeated records under a container: a feedback's <items><item>, a choice's <options><option>, an assignment's
        // <plugin_configs><plugin_config>. Each record keeps its own simple values.
        private static void ReadRecords(MoodleActivity activity, XElement settings)
        {
            foreach (var record in settings.Elements().Where(child => child.Name.LocalName != "question_instances").SelectMany(container => container.Elements()).Where(child => child.HasElements))
            {
                if (!activity.Records.TryGetValue(record.Name.LocalName, out var list))
                {
                    list = [];
                    activity.Records[record.Name.LocalName] = list;
                }

                var values = new Dictionary<string, string>(StringComparer.Ordinal);

                foreach (var value in record.Elements().Where(child => !child.HasElements && child.Value != NullValue))
                {
                    values[value.Name.LocalName] = value.Value;
                }

                list.Add(values);
            }
        }

        private MoodleBackupReadResult ReadFileReferences(MoodleBackup backup, MoodleActivity activity, string directory)
        {
            if (Find(directory, "inforef.xml") is not { } path)
            {
                return null;
            }

            if (Load(path) is not { } inforef)
            {
                return Fail(MoodleBackupErrors.InvalidXml, path);
            }

            foreach (var id in inforef.Element("fileref")?.Elements("file").Select(file => Value(file, "id")) ?? [])
            {
                if (id is not null && backup.Files.TryGetValue(id, out var file))
                {
                    activity.Files.Add(file);
                }
            }

            return null;
        }

        private MoodleBackupReadResult ReadGradeItem(MoodleActivity activity, string directory)
        {
            if (Find(directory, "grades.xml") is not { } path)
            {
                return null;
            }

            if (Load(path) is not { } grades)
            {
                return Fail(MoodleBackupErrors.InvalidXml, path);
            }

            var item = grades.Element("grade_items")?.Elements("grade_item")
                .FirstOrDefault(candidate => Value(candidate, "itemtype") == "mod" && (Value(candidate, "itemnumber") ?? "0") == "0");

            activity.GradeMax = Decimal(Value(item, "grademax"));
            activity.GradePass = Decimal(Value(item, "gradepass"));

            return null;
        }

        // From 4.5 a section can hold subsections: each is an activity of the section and a section of its own, which
        // Moodle numbers after all the others. Here it follows the section it is in.
        private static void PlaceSubsections(MoodleBackup backup, List<MoodleActivity> activities)
        {
            var subsections = backup.Sections.Where(section => section.SubsectionId is not null).ToList();

            if (subsections.Count == 0)
            {
                return;
            }

            var ordered = new List<MoodleSection>();

            foreach (var section in backup.Sections.Where(section => section.SubsectionId is null))
            {
                ordered.Add(section);

                foreach (var moduleId in section.Sequence)
                {
                    if (activities.FirstOrDefault(activity => activity.ModuleId == moduleId && activity.ModuleName == "subsection") is { } activity &&
                        subsections.FirstOrDefault(candidate => candidate.SubsectionId == activity.InstanceId) is { } subsection)
                    {
                        subsection.Name ??= activity.Name;
                        ordered.Add(subsection);
                        subsections.Remove(subsection);
                    }
                }
            }

            backup.Sections = [.. ordered, .. subsections];
        }

        // In the order of the sections and of each section's sequence; any other activity after them.
        private static List<MoodleActivity> InOrder(MoodleBackup backup, List<MoodleActivity> activities)
        {
            var left = new Dictionary<string, MoodleActivity>(StringComparer.Ordinal);
            var ordered = new List<MoodleActivity>(activities.Count);

            foreach (var activity in activities)
            {
                left.TryAdd(activity.ModuleId, activity);
            }

            foreach (var section in backup.Sections)
            {
                foreach (var moduleId in section.Sequence)
                {
                    if (left.Remove(moduleId, out var activity))
                    {
                        activity.SectionId ??= section.Id;
                        ordered.Add(activity);
                    }
                }
            }

            ordered.AddRange(activities.Where(activity => left.ContainsKey(activity.ModuleId)));

            return ordered;
        }

        private string Find(string directory, string file)
            => Combine(directory, file) is { } path && File.Exists(Path.Combine(_folder, path)) ? path : null;

        // A path inside the backup from a directory the backup names: refused when it leaves the backup.
        private string Combine(string directory, string file)
        {
            if (PackagePath.Normalize(directory + "/" + file) is not { } path)
            {
                return null;
            }

            var full = Path.GetFullPath(Path.Combine(_folder, path.Replace('/', Path.DirectorySeparatorChar)));
            var root = _folder.EndsWith(Path.DirectorySeparatorChar) ? _folder : _folder + Path.DirectorySeparatorChar;

            return full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? path : null;
        }

        // The records of people in the files of a course: this reader never needs them, and they can be most of a backup.
        // The record source reads them one by one.
        private static readonly HashSet<string> Records = new(StringComparer.Ordinal)
        {
            "attempts", "submissions", "overrides", "completeds", "completedstmp", "discussions", "entries", "sco_tracks", "userflags",
            "user_enrolments", "course_completions", "grade_grades", "subwikis", "users",
        };

        private XElement Load(string path, string alsoSkipped = null)
            => MoodleXml.Load(
                Path.Combine(_folder, path.Replace('/', Path.DirectorySeparatorChar)),
                _limits.MaxXmlCharacters,
                alsoSkipped is null ? Records : new HashSet<string>(Records, StringComparer.Ordinal) { alsoSkipped });
    }

    private static string SiteKey(string identifier)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(identifier)))[..12];

    private static DateTime? Time(string value)
        => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) && seconds > 0
            ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime
            : null;

    internal static long Long(string value)
        => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : 0;

    internal static decimal? Decimal(string value)
        => decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : null;
}
