using CrestApps.OrchardCore.Learning.Moodle.Core.Addresses;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;

namespace CrestApps.OrchardCore.Tests.Learning.Moodle;

public sealed class MoodleAddressReaderTests
{
    [Theory]
    [InlineData("/course/view.php?id=5", MoodleAddressKind.Course, "5", null)]
    [InlineData("/course/view.php?id=5&section=3", MoodleAddressKind.Course, "5", null)]
    [InlineData("/course/view.php?name=fl1", MoodleAddressKind.Course, null, "shortname:FL1")]
    [InlineData("/course/view.php?idnumber=A-1", MoodleAddressKind.Course, null, "idnumber:A-1")]
    [InlineData("/course/section.php?id=12", MoodleAddressKind.Course, null, "section:12")]
    [InlineData("/course/view.php", MoodleAddressKind.Course, null, null)]
    [InlineData("/course/view.php?id=5%27%20or%201=1", MoodleAddressKind.Course, null, null)]
    [InlineData("/course/modedit.php?update=8", MoodleAddressKind.Activity, "8", null)]
    [InlineData("/course/index.php?categoryid=2", MoodleAddressKind.Category, "2", null)]
    [InlineData("/course/", MoodleAddressKind.Catalog, null, null)]
    [InlineData("/enrol/index.php?id=5", MoodleAddressKind.Course, "5", null)]
    [InlineData("/mod/quiz/view.php?id=45", MoodleAddressKind.Activity, "45", null)]
    [InlineData("/mod/quiz/view.php?q=7", MoodleAddressKind.Activity, null, "quiz:7")]
    [InlineData("/mod/quiz/review.php?attempt=3&cmid=45", MoodleAddressKind.Activity, "45", null)]
    [InlineData("/mod/quiz/review.php?attempt=3", MoodleAddressKind.Activity, null, null)]
    [InlineData("/mod/forum/view.php?f=2", MoodleAddressKind.Activity, null, "forum:2")]
    [InlineData("/mod/forum/subscribe.php?id=2", MoodleAddressKind.Activity, null, null)]
    [InlineData("/mod/forum/index.php?id=5", MoodleAddressKind.Course, "5", null)]
    [InlineData("/mod/customcert/verify_certificate.php?code=aB3", MoodleAddressKind.Verification, "aB3", null)]
    [InlineData("/admin/tool/certificate/index.php?code=99X", MoodleAddressKind.Verification, "99X", null)]
    [InlineData("/badges/badge.php?hash=abc", MoodleAddressKind.Verification, "abc", null)]
    [InlineData("/badges/mybadges.php", MoodleAddressKind.Certificates, null, null)]
    [InlineData("/badges/view.php?type=2&id=5", MoodleAddressKind.Course, "5", null)]
    [InlineData("/pluginfile.php/57/mod_resource/content/1/Rules.pdf", MoodleAddressKind.File, null, "context:57")]
    [InlineData("/pluginfile.php?file=/57/mod_resource/content/1/Rules.pdf", MoodleAddressKind.File, null, "context:57")]
    [InlineData("/tokenpluginfile.php/0a1b/57/course/section/2/a.png", MoodleAddressKind.File, null, "context:57")]
    [InlineData("/file.php/5/rules.pdf", MoodleAddressKind.File, "5", null)]
    [InlineData("/user/profile.php?id=9", MoodleAddressKind.Person, "9", null)]
    [InlineData("/user/profile.php", MoodleAddressKind.Account, null, null)]
    [InlineData("/user/index.php?id=5", MoodleAddressKind.Course, "5", null)]
    [InlineData("/login/index.php", MoodleAddressKind.SignIn, null, null)]
    [InlineData("/login/forgot_password.php", MoodleAddressKind.ForgottenPassword, null, null)]
    [InlineData("/login/signup.php", MoodleAddressKind.Register, null, null)]
    [InlineData("/my/", MoodleAddressKind.Learning, null, null)]
    [InlineData("/my/courses.php", MoodleAddressKind.Learning, null, null)]
    [InlineData("/grade/report/overview/index.php", MoodleAddressKind.Results, null, null)]
    [InlineData("/grade/report/user/index.php?id=5", MoodleAddressKind.Course, "5", null)]
    [InlineData("/report/outline/index.php?course=5", MoodleAddressKind.Course, "5", null)]
    [InlineData("/message/index.php", MoodleAddressKind.Other, null, null)]
    [InlineData("/index.php", MoodleAddressKind.Home, null, null)]
    public void Read_TellsWhatAnAddressLeadsTo(string url, MoodleAddressKind kind, string id, string alias)
    {
        // Arrange
        var (path, query) = Split(url);

        // Act
        var address = MoodleAddressReader.Read(path, query);

        // Assert
        Assert.Equal(new MoodleAddress(kind, id, alias), address);
        Assert.True(MoodleAddressReader.IsCandidate("/moodle" + path));
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/course/forklift")]
    [InlineData("/wp-login.php")]
    [InlineData("/xmlrpc.php")]
    [InlineData("/wp-content/plugins/a.php")]
    [InlineData("/lib/ajax/service.php")]
    [InlineData("/webservice/rest/server.php")]
    [InlineData("/learning/courses/4abc/play")]
    public void Read_LeavesOtherAddressesAlone(string url)
    {
        // Arrange
        var (path, query) = Split(url);

        // Act & assert
        Assert.Null(MoodleAddressReader.Read(path, query));
        Assert.False(MoodleAddressReader.IsCandidate(path));
    }

    private static (string Path, IQueryCollection Query) Split(string url)
    {
        var at = url.IndexOf('?', StringComparison.Ordinal);

        return at < 0 ? (url, new QueryCollection()) : (url[..at], new QueryCollection(QueryHelpers.ParseQuery(url[at..])));
    }
}
