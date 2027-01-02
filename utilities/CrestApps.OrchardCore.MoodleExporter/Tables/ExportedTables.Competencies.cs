namespace CrestApps.OrchardCore.MoodleExporter.Tables;

/// <content>
/// Competencies and learning plans.
/// </content>
internal static partial class ExportedTables
{
    private static IEnumerable<ExportedTable> Competencies =>
    [
        new("competency_framework")
        {
            Columns = "shortname contextid idnumber description descriptionformat scaleid scaleconfiguration visible taxonomies timecreated timemodified usermodified",
        },
        new("competency")
        {
            Columns = """
                shortname description descriptionformat idnumber competencyframeworkid parentid path sortorder ruletype ruleoutcome ruleconfig scaleid
                scaleconfiguration timecreated timemodified usermodified
                """,
        },
        new("competency_coursecomp")
        {
            Columns = "courseid competencyid ruleoutcome sortorder",
            Skipped = "timecreated timemodified usermodified",
            Id = "CONCAT(t.courseid, ':', t.competencyid)",
            Joins = "JOIN {competency} y ON y.id = t.competencyid JOIN {competency_framework} f ON f.id = y.competencyframeworkid",
            Extra = [("idnumber", "y.idnumber"), ("frameworkid", "f.id"), ("frameworkidnumber", "f.idnumber")],
            Course = "t.courseid",
            Order = "t.courseid, t.sortorder, t.id",
        },
        new("competency_usercomp")
        {
            Columns = "userid competencyid status reviewerid proficiency grade timecreated timemodified usermodified",
            Person = "t.userid",
        },
        new("competency_usercompcourse")
        {
            Columns = "userid courseid competencyid proficiency grade timecreated timemodified usermodified",
            Id = "CONCAT(t.courseid, ':', t.userid, ':', t.competencyid)",
            Course = "t.courseid",
            Person = "t.userid",
            Order = "t.courseid, t.id",
        },
        new("competency_template")
        {
            Columns = "shortname contextid description descriptionformat visible duedate timecreated timemodified usermodified",
        },
        new("competency_templatecomp")
        {
            Columns = "templateid competencyid timecreated timemodified usermodified sortorder",
            Order = "t.templateid, t.sortorder, t.id",
        },
        new("competency_templatecohort")
        {
            Columns = "templateid cohortid timecreated timemodified usermodified",
        },
        new("competency_plan")
        {
            Columns = "name description descriptionformat userid templateid origtemplateid status duedate reviewerid timecreated timemodified usermodified",
            Person = "t.userid",
        },
    ];
}
