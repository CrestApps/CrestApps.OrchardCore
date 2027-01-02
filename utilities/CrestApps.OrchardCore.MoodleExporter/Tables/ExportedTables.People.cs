namespace CrestApps.OrchardCore.MoodleExporter.Tables;

/// <content>
/// People, their roles and the groups of them that span the site.
/// </content>
internal static partial class ExportedTables
{
    private static IEnumerable<ExportedTable> People =>
    [
        new("user")
        {
            Columns = """
                auth confirmed policyagreed deleted suspended username idnumber firstname lastname email phone1 phone2 institution department address city country
                lang theme timezone firstaccess lastaccess lastlogin currentlogin picture description descriptionformat mailformat maildigest maildisplay
                autosubscribe trackforums timecreated timemodified trustbitmask lastnamephonetic firstnamephonetic middlename alternatename
                """,
            Skipped = "lastip mnethostid emailstop calendartype imagealt moodlenetprofile?",
            Secrets = "password secret",
            Person = "t.id",
        },
        new("user_info_data")
        {
            Columns = "userid fieldid data",
            Skipped = "dataformat",
            Joins = "JOIN {user_info_field} f ON f.id = t.fieldid",
            Extra = [("shortname", "f.shortname"), ("datatype", "f.datatype")],
            Person = "t.userid",
            Order = "t.userid, t.id",
        },
        new("role")
        {
            Columns = "name shortname description sortorder archetype",
        },
        new("role_assignments")
        {
            Columns = "roleid userid timemodified modifierid component itemid sortorder",
            Skipped = "contextid",
            Joins = "JOIN {context} x ON x.id = t.contextid LEFT JOIN {course_modules} cm ON x.contextlevel = 70 AND cm.id = x.instanceid",
            Extra = [("contextlevel", "x.contextlevel"), ("instanceid", "x.instanceid"), ("courseid", "CASE x.contextlevel WHEN 50 THEN x.instanceid WHEN 70 THEN cm.course END")],
            Where = "x.contextlevel IN (10, 40, 50, 70)",
            Course = "CASE x.contextlevel WHEN 50 THEN x.instanceid WHEN 70 THEN cm.course END",
            IsCourseOptional = true,
            Person = "t.userid",
        },
        new("cohort")
        {
            Columns = "contextid name idnumber description descriptionformat visible component timecreated timemodified",
            Skipped = "theme",
            Joins = "JOIN {context} x ON x.id = t.contextid",
            Extra = [("contextlevel", "x.contextlevel"), ("instanceid", "x.instanceid")],
        },
        new("cohort_members")
        {
            Columns = "cohortid userid timeadded",
            Person = "t.userid",
            Order = "t.cohortid, t.id",
        },
    ];

    /// <summary>
    /// Gets the tables of which only the number of rows is told: they are not moved.
    /// </summary>
    private static IEnumerable<ExportedTable> Counted =>
    [
        new("logstore_standard_log") { IsCountedOnly = true, IsOptional = true },
        new("messages") { IsCountedOnly = true },
        new("post") { IsCountedOnly = true },
        new("competency_userevidence") { IsCountedOnly = true },
    ];
}
