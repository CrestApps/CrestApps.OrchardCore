using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.Extensions.Localization;
using Moq;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// The states of projects, tasks and change orders are shown by name, never as enum names such as "InProgress", and the
/// menu items that move them are in Title Case.
/// </summary>
public sealed class ProjectStatusNamesTests
{
    private static readonly IStringLocalizer _localizer = KeyLocalizer();

    [Fact]
    public void TaskStates_AreNamedForPeople()
    {
        // Act
        var names = Enum.GetValues<ProjectTaskStatus>().ToDictionary(status => status, status => ProjectStatusNames.Of(_localizer, status).Value);
        var actions = Enum.GetValues<ProjectTaskStatus>().ToDictionary(status => status, status => ProjectStatusNames.MarkAs(_localizer, status).Value);

        // Assert
        Assert.Equal("In progress", names[ProjectTaskStatus.InProgress]);
        Assert.Equal("Not started", names[ProjectTaskStatus.NotStarted]);
        Assert.Equal("Mark in progress", actions[ProjectTaskStatus.InProgress]);
        Assert.Equal("Mark not started", actions[ProjectTaskStatus.NotStarted]);
        Assert.Equal(names.Count, names.Values.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(actions.Count, actions.Values.Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain(actions.Values, action => action.Contains("InProgress", StringComparison.Ordinal) || action.Contains("NotStarted", StringComparison.Ordinal));
    }

    [Fact]
    public void ProjectAndChangeOrderStates_AreNamedForPeople()
    {
        // Act
        var projects = Enum.GetValues<ProjectStatus>().Select(status => ProjectStatusNames.Of(_localizer, status).Value).ToList();
        var moves = Enum.GetValues<ProjectStatus>().Select(status => ProjectStatusNames.MoveTo(_localizer, status).Value).ToList();
        var changeOrders = Enum.GetValues<ChangeOrderStatus>().Select(status => ProjectStatusNames.Of(_localizer, status).Value).ToList();

        // Assert
        Assert.Contains("On hold", projects);
        Assert.Contains("Put on hold", moves);
        Assert.Contains("Waiting for approval", changeOrders);
        Assert.Equal(projects.Count, projects.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(moves.Count, moves.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(changeOrders.Count, changeOrders.Distinct(StringComparer.Ordinal).Count());
        Assert.DoesNotContain("OnHold", projects.Concat(moves));
    }

    private static IStringLocalizer KeyLocalizer()
    {
        var localizer = new Mock<IStringLocalizer>();
        localizer.Setup(value => value[It.IsAny<string>()]).Returns((string name) => new LocalizedString(name, name));

        return localizer.Object;
    }
}
