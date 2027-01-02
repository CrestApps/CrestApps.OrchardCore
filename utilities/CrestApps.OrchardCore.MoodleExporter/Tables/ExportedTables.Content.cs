namespace CrestApps.OrchardCore.MoodleExporter.Tables;

/// <content>
/// The content that goes to an archive.
/// </content>
internal static partial class ExportedTables
{
    private static IEnumerable<ExportedTable> Content =>
    [
        new("forum")
        {
            Columns = """
                course type name intro introformat duedate cutoffdate assessed assesstimestart assesstimefinish scale grade_forum maxbytes maxattachments
                forcesubscribe trackingtype rsstype rssarticles timemodified warnafter blockafter blockperiod completiondiscussions completionreplies completionposts
                displaywordcount lockdiscussionafter showimmediately?
                """,
            Skipped = "grade_forum_notify",
            Module = "forum",
        },
        new("forum_discussions")
        {
            Columns = "forum name firstpost userid groupid assessed timemodified usermodified timestart timeend pinned timelocked",
            Skipped = "course",
            Module = "forum",
            Joins = "JOIN {forum_discussions} t ON t.forum = a.id",
        },
        new("forum_posts")
        {
            Columns = "discussion parent userid created modified mailed subject message messageformat messagetrust attachment totalscore mailnow deleted privatereplyto",
            Skipped = "wordcount charcount",
            Module = "forum",
            Joins = "JOIN {forum_discussions} d ON d.forum = a.id JOIN {forum_posts} t ON t.discussion = d.id",
            Order = "d.id, t.id",
        },
        new("glossary")
        {
            Columns = """
                course name intro introformat allowduplicatedentries displayformat mainglossary showspecial showalphabet showall allowcomments allowprintview
                usedynalink defaultapproval globalglossary entbypage editalways rsstype rssarticles assessed assesstimestart assesstimefinish scale timecreated
                timemodified completionentries
                """,
            Skipped = "approvaldisplayformat",
            Module = "glossary",
        },
        new("glossary_entries")
        {
            Columns = """
                glossaryid userid concept definition definitionformat definitiontrust attachment timecreated timemodified teacherentry sourceglossaryid usedynalink
                casesensitive fullmatch approved
                """,
            Module = "glossary",
            Joins = "JOIN {glossary_entries} t ON t.glossaryid = a.id",
        },
        new("wiki")
        {
            Columns = "course name intro introformat timecreated timemodified firstpagetitle wikimode defaultformat forceformat editbegin editend",
            Module = "wiki",
        },
        new("wiki_pages")
        {
            Columns = "subwikiid title cachedcontent timecreated timemodified timerendered userid pageviews readonly",
            Module = "wiki",
            Joins = "JOIN {wiki_subwikis} w ON w.wikiid = a.id JOIN {wiki_pages} t ON t.subwikiid = w.id",
            Order = "w.id, t.id",
        },
        new("data")
        {
            Columns = """
                course name intro introformat comments timeavailablefrom timeavailableto timeviewfrom timeviewto requiredentries requiredentriestoview maxentries
                rssarticles approval manageapproved scale assessed assesstimestart assesstimefinish defaultsort defaultsortdir editany notification timemodified
                completionentries
                """,
            Skipped = """
                singletemplate listtemplate listtemplateheader listtemplatefooter addtemplate rsstemplate rsstitletemplate csstemplate jstemplate asearchtemplate
                config
                """,
            Module = "data",
        },
        new("data_fields")
        {
            Columns = "dataid type name description required param1 param2 param3",
            Skipped = "param4 param5 param6 param7 param8 param9 param10",
            Module = "data",
            Joins = "JOIN {data_fields} t ON t.dataid = a.id",
        },
        new("data_records")
        {
            Columns = "userid groupid dataid timecreated timemodified approved",
            Module = "data",
            Joins = "JOIN {data_records} t ON t.dataid = a.id",
        },
        new("data_content")
        {
            Columns = "fieldid recordid content content1 content2 content3 content4",
            Module = "data",
            Joins = "JOIN {data_records} r ON r.dataid = a.id JOIN {data_content} t ON t.recordid = r.id",
            Order = "r.id, t.id",
        },
        new("book")
        {
            Columns = "course name intro introformat numbering navstyle customtitles timecreated timemodified",
            Skipped = "revision",
            Module = "book",
        },
        new("book_chapters")
        {
            Columns = "bookid pagenum subchapter title content contentformat hidden timemodified importsrc",
            Skipped = "timecreated",
            Module = "book",
            Joins = "JOIN {book_chapters} t ON t.bookid = a.id",
            Order = "t.pagenum, t.id",
        },
        new("lesson")
        {
            Columns = """
                course name intro introformat practice modattempts usepassword dependency conditions grade custom ongoing usemaxgrade maxanswers maxattempts review
                nextpagedefault feedback minquestions maxpages timelimit retake activitylink mediafile mediaheight mediawidth mediaclose slideshow width height
                bgcolor displayleft displayleftif progressbar available deadline timemodified completionendreached completiontimespent allowofflineattempts
                """,
            Secrets = "password",
            Module = "lesson",
        },
        new("lesson_pages")
        {
            Columns = "lessonid prevpageid nextpageid qtype qoption layout display timecreated timemodified title contents contentsformat",
            Module = "lesson",
            Joins = "JOIN {lesson_pages} t ON t.lessonid = a.id",
        },
    ];
}
