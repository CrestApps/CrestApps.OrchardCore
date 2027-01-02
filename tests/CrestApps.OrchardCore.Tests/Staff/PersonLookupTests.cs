using System.Security.Claims;
using CrestApps.OrchardCore.Staff.Core.Services;
using CrestApps.OrchardCore.Staff.Models;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Users;
using Microsoft.AspNetCore.Identity;
using Moq;
using OrchardCore.Users;

namespace CrestApps.OrchardCore.Tests.Staff;

/// <summary>
/// Finding a person by the words people use for them: one match is taken only when everyone who could have the name was
/// looked at.
/// </summary>
public sealed class PersonLookupTests
{
    [Fact]
    public async Task OneMatch_IsThePerson()
    {
        // Arrange
        var lookup = Create([Person("u1", "ana.lima", "Ana Lima"), Person("u2", "ana.reyes", "Ana Reyes")]);

        // Act
        var (person, problem) = await lookup.FindPersonAsync("ana lima", new ClaimsPrincipal(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(problem);
        Assert.Equal("u1", person.UserId);
    }

    [Fact]
    public async Task TwoNamesakes_AreNamedForTheUserToChoose()
    {
        // Arrange
        var lookup = Create([Person("u1", "ana.lima", "Ana Lima"), Person("u2", "ana.lima2", "Ana Lima")]);

        // Act
        var (person, problem) = await lookup.FindPersonAsync("Ana Lima", new ClaimsPrincipal(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(person);
        Assert.Contains("ana.lima, ana.lima2", problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMatchInACutOffSearch_IsNotTaken(bool hasMatch)
    {
        // Arrange: as many people as a search returns have "ana" in their user name, so a namesake may be left out.
        var users = Enumerable.Range(0, 600).Select(number => Person("x" + number, $"ana{number:000}", "Ana " + number)).ToList();

        if (hasMatch)
        {
            users.Insert(0, Person("u1", "ana.lima", "Ana Lima"));
        }

        var lookup = Create(users);

        // Act
        var (person, problem) = await lookup.FindPersonAsync("Ana Lima", new ClaimsPrincipal(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(person);
        Assert.Contains("Give the user name or the email address", problem, StringComparison.Ordinal);
        Assert.Equal(hasMatch, problem.Contains("ana.lima", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AUserNameOrMe_IsThePerson_HoweverManyHaveTheName()
    {
        // Arrange
        var users = Enumerable.Range(0, 600).Select(number => Person("x" + number, $"ana{number:000}", "Ana")).ToList();
        var lookup = Create(users);
        var caller = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "x7")], "test"));

        // Act
        var (byName, _) = await lookup.FindPersonAsync("ana003", caller, TestContext.Current.CancellationToken);
        var (me, _) = await lookup.FindPersonAsync("me", caller, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("x3", byName.UserId);
        Assert.Equal("x7", me.UserId);
    }

    [Fact]
    public async Task AStaffMember_IsFoundByTheNameInTheDirectory()
    {
        // Arrange: the user's own display name is only the user name.
        var directory = new Mock<IStaffDirectory>();

        directory.Setup(service => service.SearchAsync("Ana Lima", null, true, It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new StaffMember { ItemId = "s1", UserId = "u1", DisplayName = "Ana Lima" }]);
        directory.Setup(service => service.GetNamesByUserIdAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, string> { ["u1"] = "Ana Lima" });

        var lookup = Create([Person("u1", "alima", "alima")], directory.Object);

        // Act
        var (person, problem) = await lookup.FindPersonAsync("Ana Lima", new ClaimsPrincipal(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(problem);
        Assert.Equal(("u1", "Ana Lima"), (person.UserId, person.DisplayName));
    }

    private static UserSearchResult Person(string id, string userName, string displayName)
        => new() { UserId = id, UserName = userName, DisplayName = displayName, IsEnabled = true };

    private static PersonLookup Create(List<UserSearchResult> users, IStaffDirectory directory = null)
    {
        var search = new Mock<IUserSearchService>();

        search.Setup(service => service.SearchAsync(It.IsAny<UserSearchQuery>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((UserSearchQuery query, CancellationToken _) => users.Where(user => user.UserName.Contains(query.Text, StringComparison.OrdinalIgnoreCase)).Take(query.MaxResults).ToArray());
        search.Setup(service => service.GetAsync(It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IEnumerable<string> ids, CancellationToken _) => users.Where(user => ids.Contains(user.UserId)).ToArray());

        var manager = new Mock<UserManager<IUser>>(new Mock<IUserStore<IUser>>().Object, null, null, null, null, null, null, null, null);

        IUser Find(Func<UserSearchResult, bool> match)
            => users.FirstOrDefault(match) is { } user ? Mock.Of<IUser>(value => value.UserName == user.UserName) : null;

        manager.Setup(value => value.FindByIdAsync(It.IsAny<string>())).ReturnsAsync((string id) => Find(user => user.UserId == id));
        manager.Setup(value => value.FindByNameAsync(It.IsAny<string>())).ReturnsAsync((string name) => Find(user => user.UserName == name));
        manager.Setup(value => value.GetUserIdAsync(It.IsAny<IUser>())).ReturnsAsync((IUser user) => users.First(entry => entry.UserName == user.UserName).UserId);

        return new PersonLookup(search.Object, manager.Object, directory);
    }
}
