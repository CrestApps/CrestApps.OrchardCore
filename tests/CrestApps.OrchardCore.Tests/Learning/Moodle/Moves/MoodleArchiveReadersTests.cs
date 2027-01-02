using CrestApps.OrchardCore.Learning.Moodle.Core;
using CrestApps.OrchardCore.Learning.Moodle.Core.Archives;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.Learning.Moodle.Moves.Archive;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle.Moves;

/// <summary>
/// What the archive keeps of activities the lab has none of. The files have the structure that the backup code of Moodle
/// 5.3 writes.
/// </summary>
public sealed class MoodleArchiveReadersTests
{
    [Fact]
    public async Task AWikiPage_IsKeptAsMoodleShowedIt_WithItsCommentsAndPictures()
    {
        // Arrange
        using var folder = new TempFolder();
        var course = Course().Other(1, 20, "wiki", "Handbook");
        course.File(900, "mod_wiki", "attachments", "mast.png", MoodleBackupBuilder.Png(), "image/png", itemId: 8);
        course.File(900, "mod_wiki", "attachments", "other.png", MoodleBackupBuilder.Png(), "image/png", itemId: 8);
        await using var source = await OpenAsync(folder, course, "wiki_20", new()
        {
            ["wiki.xml"] = """
                <activity id="3" moduleid="20" modulename="wiki" contextid="900"><wiki id="3"><name>Handbook</name><intro></intro>
                <subwikis><subwiki id="8"><groupid>0</groupid><userid>0</userid>
                <pages><page id="5"><title>Masts</title><cachedcontent>&lt;p&gt;Look up &lt;img src="https://moodle.example.test/pluginfile.php/900/mod_wiki/attachments/8/mast.png"&gt;&lt;/p&gt;</cachedcontent>
                <timemodified>1739361600</timemodified><userid>4</userid><versions><version id="6"><content>Old</content><userid>3</userid></version></versions></page></pages>
                </subwiki></subwikis></wiki></activity>
                """,
            ["comments.xml"] = """
                <comments><comment id="2"><component>mod_wiki</component><commentarea>wiki_page</commentarea><itemid>5</itemid><content>Second</content><format>0</format><userid>4</userid><timecreated>1739361700</timecreated></comment>
                <comment id="1"><component>mod_wiki</component><commentarea>wiki_page</commentarea><itemid>5</itemid><content>First</content><format>0</format><userid>3</userid><timecreated>1739361650</timecreated></comment></comments>
                """,
        });

        // Act
        var draft = Assert.Single(await BuildAsync(new MoodleWikiArchiveReader(), source));

        // Assert
        Assert.Equal("Masts", draft.Title);
        Assert.Equal(["5 4", "comment-1 3", "comment-2 4"], draft.Posts.Select(post => $"{post.Id} {post.PersonId}"));
        Assert.Equal("""<p>Look up <img src="@@PLUGINFILE@@/mast.png"></p>""", draft.Posts[0].Text);
        Assert.Equal(["mast.png"], draft.Posts[0].Files.Select(file => file.Get("filename")));
        Assert.Equal(new DateTime(2025, 2, 12, 12, 0, 0, DateTimeKind.Utc), draft.Posts[0].WrittenUtc);
    }

    [Fact]
    public async Task AnEntryOfADatabase_ListsWhatItsFieldsHold()
    {
        // Arrange
        using var folder = new TempFolder();
        await using var source = await OpenAsync(folder, Course().Other(1, 21, "data", "Machines"), "data_21", new()
        {
            ["data.xml"] = """
                <activity id="4" moduleid="21" modulename="data" contextid="901"><data id="4"><name>Machines</name><intro></intro>
                <fields><field id="1"><type>date</type><name>Bought</name></field><field id="2"><type>text</type><name>Model</name></field><field id="3"><type>url</type><name>Maker</name></field><field id="4"><type>menu</type><name>Empty</name></field></fields>
                <records><record id="7"><userid>4</userid><timecreated>1739361600</timecreated><contents>
                <content id="71"><fieldid>1</fieldid><content>1739318400</content></content>
                <content id="72"><fieldid>2</fieldid><content>A &amp;lt;b&amp;gt; 8</content></content>
                <content id="73"><fieldid>3</fieldid><content>https://maker.example.test</content><content1>The maker</content1></content>
                <content id="74"><fieldid>4</fieldid><content></content></content>
                </contents></record></records></data></activity>
                """,
        });

        // Act
        var draft = Assert.Single(await BuildAsync(new MoodleDatabaseArchiveReader(), source));

        // Assert
        Assert.Equal(MoodleArchiveKinds.Database, draft.Kind);
        Assert.Equal("A <b> 8", draft.Title);
        Assert.Equal(
            """<dl><dt>Bought</dt><dd>2025-02-12</dd><dt>Model</dt><dd>A &amp;lt;b&amp;gt; 8</dd><dt>Maker</dt><dd><a href="https://maker.example.test">The maker</a></dd></dl>""",
            Assert.Single(draft.Posts).Text);
    }

    [Fact]
    public async Task ABookAndALesson_AreKeptInTheOrderTheyAreRead()
    {
        // Arrange
        using var folder = new TempFolder();
        var course = Course()
            .Other(1, 22, "book", "Manual")
            .Other(1, 23, "lesson", "Ramps")
            .Other(1, 24, "chat", "Empty");
        await using var source = await OpenAsync(folder, course, "book_22", new()
        {
            ["book.xml"] = """
                <activity id="5" moduleid="22" modulename="book" contextid="902"><book id="5"><name>Manual</name><intro>&lt;p&gt;Read me&lt;/p&gt;</intro><introformat>1</introformat>
                <chapters><chapter id="2"><pagenum>2</pagenum><title>Park</title><content>&lt;p&gt;B&lt;/p&gt;</content></chapter><chapter id="3"><pagenum>1</pagenum><title>Check</title><content>&lt;p&gt;A&lt;/p&gt;</content></chapter></chapters></book></activity>
                """,
            ["../lesson_23/lesson.xml"] = """
                <activity id="6" moduleid="23" modulename="lesson" contextid="903"><lesson id="6"><name>Ramps</name><intro></intro><password>secret</password>
                <pages><page id="12"><prevpageid>11</prevpageid><nextpageid>0</nextpageid><title>Down</title><contents>&lt;p&gt;2&lt;/p&gt;</contents></page><page id="11"><prevpageid>0</prevpageid><nextpageid>12</nextpageid><title>Up</title><contents>&lt;p&gt;1&lt;/p&gt;</contents></page></pages></lesson></activity>
                """,
        });

        // Act
        var drafts = await BuildAsync(new MoodleActivityArchiveReader(), source);

        // Assert
        Assert.Equal(["Manual: , Check, Park", "Ramps: Up, Down"], drafts.Select(draft => $"{draft.Title}: {string.Join(", ", draft.Posts.Select(post => post.Title))}"));
        Assert.Equal("<p>Read me</p>", drafts[0].Posts[0].Text);
        Assert.Null((await ReadAsync(source, MoodleTables.Lessons))[0].Get("password"));
    }

    [Theory]
    [InlineData("<b>x</b>\ny", "2", "<p>&lt;b&gt;x&lt;/b&gt;<br />y</p>")]
    [InlineData("**x**", "4", "<p>**x**</p>")]
    [InlineData("one\r\n<b>two</b>", "0", "<p>one<br /><b>two</b></p>")]
    [InlineData("<p>one</p>\n<p>two</p>", "1", "<p>one</p>\n<p>two</p>")]
    [InlineData("  ", "1", null)]
    public void ToHtml_KeepsWhatTheAuthorSaw(string text, string format, string expected)
        => Assert.Equal(expected, MoodleArchiveText.ToHtml(text, format));

    [Theory]
    [InlineData("""<a href="view.php?id=3">x</a>""", "<a>x</a>")]
    [InlineData("""<a href="$@FORUMVIEWBYID*3@$">x</a>""", "<a>x</a>")]
    [InlineData("""<a href="https://example.test/">x</a>""", """<a href="https://example.test/">x</a>""")]
    [InlineData("""<a href="@@PLUGINFILE@@/a.pdf">x</a>""", """<a href="@@PLUGINFILE@@/a.pdf">x</a>""")]
    public void DropOwnLinks_KeepsOnlyLinksThatLeadSomewhere(string html, string expected)
        => Assert.Equal(expected, MoodleArchiveText.DropOwnLinks(html));

    [Fact]
    public void ForSearch_HasTitlesTextsAndFileNames_InLowerCase()
    {
        // Arrange
        var item = new MoodleArchiveItem
        {
            Title = "Load LIMITS",
            ActivityTitle = "Questions",
            Posts = [new MoodleArchivePost { Html = "<p>How&nbsp;much</p><table><tr><td>A</td><td>B</td></tr></table>", Files = [new MoodleArchiveFile { FileName = "Sign.PNG" }] }],
        };

        // Act & Assert
        Assert.Equal("questions\nload limits\nhow much a b\nsign.png", MoodleArchiveText.ForSearch(item));
    }

    private static MoodleBackupBuilder Course()
        => new MoodleBackupBuilder(93, "Archive course") { IncludesPeople = true }.Section(1, 1, "Start");

    private static async Task<MoodleBackupRecordSource> OpenAsync(TempFolder folder, MoodleBackupBuilder course, string activity, Dictionary<string, string> files)
    {
        using var backup = new MemoryStream(course.BuildZip());
        var extracted = MoodleBackupReader.ExtractAndRead(backup, folder.Path, new MoodleBackupLimits(), TestContext.Current.CancellationToken);

        Assert.True(extracted.Succeeded, extracted.Error);

        foreach (var (name, xml) in files)
        {
            await File.WriteAllTextAsync(Path.Combine(folder.Path, "activities", activity, name), xml, TestContext.Current.CancellationToken);
        }

        var result = MoodleBackupRecordSource.Open([folder.Path], new MoodleBackupLimits());

        Assert.True(result.Error is null, result.Error + " " + result.ErrorDetail);

        return result.Source;
    }

    private static async Task<List<MoodleArchiveDraft>> BuildAsync(IMoodleArchiveReader reader, MoodleBackupRecordSource source)
    {
        Assert.True(reader.CanRead(source));

        var rows = await MoodleArchiveRows.GetAsync(source);
        var drafts = new List<MoodleArchiveDraft>();

        await foreach (var record in reader.ReadAsync(source, TestContext.Current.CancellationToken))
        {
            drafts.Add(reader.Build(record, rows));
        }

        return drafts;
    }

    private static async Task<List<MoodleRecord>> ReadAsync(MoodleBackupRecordSource source, string table)
    {
        var records = new List<MoodleRecord>();

        await foreach (var record in source.ReadAsync(table, TestContext.Current.CancellationToken))
        {
            records.Add(record);
        }

        return records;
    }
}
