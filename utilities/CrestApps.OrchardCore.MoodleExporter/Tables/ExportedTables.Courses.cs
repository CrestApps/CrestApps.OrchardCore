namespace CrestApps.OrchardCore.MoodleExporter.Tables;

/// <content>
/// Courses, what they are made of, and the records of a course itself.
/// </content>
internal static partial class ExportedTables
{
    private static IEnumerable<ExportedTable> Courses =>
    [
        new("course_categories")
        {
            Columns = "name idnumber description descriptionformat parent sortorder visible timemodified depth path",
            Skipped = "coursecount visibleold theme",
        },
        new("course")
        {
            Columns = """
                category sortorder fullname shortname idnumber summary summaryformat format showgrades newsitems startdate enddate marker maxbytes legacyfiles
                showreports visible groupmode groupmodeforce defaultgroupingid lang theme timecreated timemodified requested enablecompletion completionnotify
                showactivitydates showcompletionconditions
                """,
            Skipped = "relativedatesmode visibleold downloadcontent calendartype cacherev originalcourseid pdfexportfont? enableaitools? deletioninprogress?",
            Course = "t.id",
        },
        new("course_modules")
        {
            Columns = """
                course instance idnumber added score indent visible visibleoncoursepage visibleold groupmode groupingid completion completiongradeitemnumber
                completionview completionexpected completionpassgrade showdescription downloadcontent
                """,
            Skipped = "module section availability deletioninprogress lang enableaitools? enabledaiactions?",
            Joins = "JOIN {modules} m ON m.id = t.module JOIN {course_sections} s ON s.id = t.section",
            Extra = [("modulename", "m.name"), ("sectionid", "s.id"), ("sectionnumber", "s.section")],
            Where = "t.deletioninprogress = 0",
            Course = "t.course",
            Order = "t.course, t.id",
        },
        new("groups")
        {
            Columns = "courseid idnumber name description descriptionformat picture timecreated timemodified visibility? participation?",
            Secrets = "enrolmentkey",
            Course = "t.courseid",
            Order = "t.courseid, t.id",
        },
        new("groups_members")
        {
            Columns = "groupid userid timeadded component itemid",
            Joins = "JOIN {groups} g ON g.id = t.groupid",
            Extra = [("courseid", "g.courseid")],
            Course = "g.courseid",
            Person = "t.userid",
            Order = "g.courseid, g.id, t.id",
        },
        new("groupings")
        {
            Columns = "courseid name idnumber description descriptionformat timecreated timemodified",
            Skipped = "configdata",
            Course = "t.courseid",
            Order = "t.courseid, t.id",
        },
        new("groupings_groups")
        {
            Columns = "groupingid groupid timeadded",
            Joins = "JOIN {groupings} g ON g.id = t.groupingid",
            Extra = [("courseid", "g.courseid")],
            Course = "g.courseid",
            Order = "g.courseid, g.id, t.id",
        },
        new("enrol")
        {
            Columns = """
                enrol status courseid name enrolperiod enrolstartdate enrolenddate expirynotify expirythreshold notifyall roleid customint1 customint2 customint3
                customint4 customint5 customint6 timecreated timemodified
                """,
            Skipped = """
                sortorder cost currency customint7 customint8 customchar1 customchar2 customchar3 customdec1 customdec2 customtext1 customtext2 customtext3
                customtext4
                """,
            Secrets = "password",
            Course = "t.courseid",
            Order = "t.courseid, t.sortorder, t.id",
        },
        new("user_enrolments")
        {
            Columns = "status enrolid userid timestart timeend modifierid timecreated timemodified",
            Joins = "JOIN {enrol} e ON e.id = t.enrolid",
            Extra = [("courseid", "e.courseid")],
            Course = "e.courseid",
            Person = "t.userid",
            Order = "e.courseid, e.id, t.id",
        },
        new("course_modules_completion")
        {
            Columns = "coursemoduleid userid completionstate timemodified",
            Skipped = "overrideby",
            Joins = "JOIN {course_modules} cm ON cm.id = t.coursemoduleid",
            Extra = [("courseid", "cm.course")],
            Where = "cm.deletioninprogress = 0",
            Course = "cm.course",
            Person = "t.userid",
            Order = "cm.course, cm.id, t.id",
        },
        new("course_completion_criteria")
        {
            Columns = "course criteriatype module moduleinstance courseinstance enrolperiod timeend gradepass role",
            Course = "t.course",
            Order = "t.course, t.id",
        },
        new("course_completions")
        {
            Columns = "userid course timeenrolled timestarted timecompleted reaggregate",
            Course = "t.course",
            Person = "t.userid",
            Order = "t.course, t.id",
        },
        new("scale")
        {
            Columns = "courseid userid name scale description descriptionformat timemodified",
        },
        new("grade_categories")
        {
            Columns = "courseid parent depth path fullname aggregation keephigh droplow aggregateonlygraded aggregateoutcomes timecreated timemodified hidden",
            Course = "t.courseid",
            Order = "t.courseid, t.id",
        },
        new("grade_letters")
        {
            Columns = "contextid lowerboundary letter",
            Joins = "JOIN {context} x ON x.id = t.contextid",
            Extra = [("contextlevel", "x.contextlevel"), ("courseid", "CASE x.contextlevel WHEN 50 THEN x.instanceid END")],
            Where = "x.contextlevel IN (10, 40, 50)",
            Course = "CASE x.contextlevel WHEN 50 THEN x.instanceid END",
            IsCourseOptional = true,
            Order = "t.contextid, t.lowerboundary DESC, t.id",
        },
        new("grade_items")
        {
            Columns = """
                courseid categoryid itemname itemtype itemmodule iteminstance itemnumber idnumber calculation gradetype grademax grademin scaleid gradepass multfactor
                plusfactor aggregationcoef aggregationcoef2 sortorder display hidden locked locktime needsupdate weightoverride timecreated timemodified
                """,
            Skipped = "iteminfo outcomeid decimals",
            Joins = "LEFT JOIN {modules} m ON t.itemtype = 'mod' AND m.name = t.itemmodule LEFT JOIN {course_modules} cm ON cm.module = m.id AND cm.instance = t.iteminstance AND cm.course = t.courseid",
            Extra = [("coursemoduleid", "cm.id")],
            Course = "t.courseid",
            Order = "t.courseid, t.id",
        },
        new("grade_grades")
        {
            Columns = """
                itemid userid rawgrade rawgrademax rawgrademin rawscaleid usermodified finalgrade hidden locked locktime exported overridden excluded feedback
                feedbackformat informationformat timecreated timemodified aggregationstatus aggregationweight
                """,
            Skipped = "information deductedmark?",
            Joins = "JOIN {grade_items} i ON i.id = t.itemid",
            Extra = [("courseid", "i.courseid")],
            Course = "i.courseid",
            Person = "t.userid",
            Order = "i.courseid, i.id, t.id",
        },
        new("comments")
        {
            Columns = "contextid component commentarea itemid content format userid timecreated",
            Joins = "JOIN {context} x ON x.id = t.contextid JOIN {course_modules} cm ON cm.id = x.instanceid",
            Extra = [("coursemoduleid", "cm.id"), ("courseid", "cm.course")],
            Where = "x.contextlevel = 70",
            Course = "cm.course",
            Order = "cm.course, cm.id, t.id",
        },
        new("badge")
        {
            Course = "t.courseid",
            IsCourseOptional = true,
            Columns = """
                name description timecreated timemodified usercreated usermodified issuername issuerurl issuercontact expiredate expireperiod type courseid message
                messagesubject attachment notification status version language imagecaption
                """,
            Skipped = "nextcron imageauthorname? imageauthoremail? imageauthorurl?",
        },
        new("badge_issued")
        {
            Joins = "JOIN {badge} b ON b.id = t.badgeid",
            Course = "b.courseid",
            IsCourseOptional = true,
            Columns = "badgeid userid uniquehash dateissued dateexpire visible issuernotified",
            Person = "t.userid",
            Order = "t.badgeid, t.id",
        },
        new("files")
        {
            Columns = """
                contenthash contextid component filearea itemid filepath filename userid filesize mimetype status source author license timecreated timemodified
                sortorder
                """,
            Skipped = "pathnamehash referencefileid",
            Joins = "JOIN {context} x ON x.id = t.contextid LEFT JOIN {course_modules} cm ON x.contextlevel = 70 AND cm.id = x.instanceid",
            Extra = [("contextlevel", "x.contextlevel"), ("courseid", "CASE x.contextlevel WHEN 50 THEN x.instanceid WHEN 70 THEN cm.course END")],
            Where = """
                t.filename <> '.' AND t.component <> 'backup' AND t.filearea <> 'draft'
                AND (x.contextlevel IN (50, 70) OR (t.component = 'user' AND t.filearea = 'icon') OR t.component = 'badges')
                """,
            Course = "CASE x.contextlevel WHEN 50 THEN x.instanceid WHEN 70 THEN cm.course END",
            IsCourseOptional = true,
            Person = """
                CASE WHEN t.component = 'user' THEN x.instanceid
                     WHEN t.component LIKE 'assignsubmission%' OR (t.component = 'question' AND t.filearea LIKE 'response%') THEN t.userid
                     WHEN t.component LIKE 'assignfeedback%' THEN (SELECT g.userid FROM {assign_grades} g WHERE g.id = t.itemid) END
                """,
        },
    ];
}
