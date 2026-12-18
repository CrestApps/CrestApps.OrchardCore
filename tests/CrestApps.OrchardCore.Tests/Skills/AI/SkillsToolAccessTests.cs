using System.Security.Claims;
using CrestApps.OrchardCore.Skills;
using CrestApps.OrchardCore.Skills.AI;
using CrestApps.OrchardCore.Skills.Models;
using CrestApps.OrchardCore.Skills.Services;
using CrestApps.OrchardCore.Tests.Agent;
using CrestApps.OrchardCore.Tests.AI.Access;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Skills.AI;

/// <summary>
/// Who may call the tools that change somebody's skills and certificates: whoever may assign skills, for the people they
/// manage. The caller manages the staff member Ana, and not Ben.
/// </summary>
public sealed class SkillsToolAccessTests
{
    [Theory]
    [InlineData(SaveSkillAssignmentTool.TheName)]
    [InlineData(SaveCertificateTool.TheName)]
    public async Task AToolThatNamesAPerson_WorksForThePeopleTheCallerManages(string toolName)
    {
        // Arrange
        using var services = CreateServices();

        // Act
        var own = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["subjectKind"] = "staff", ["subjectId"] = "ana" });
        var user = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["subjectKind"] = "User", ["subjectId"] = "luis" });
        var foreign = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["subjectKind"] = "Staff", ["subjectId"] = "ben" });
        var unknownKind = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["subjectKind"] = "Robot", ["subjectId"] = "ana" });
        var unnamed = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["subjectId"] = "ana" });

        // Assert
        Assert.True(own.IsAllowed);
        Assert.True(user.IsAllowed);
        Assert.False(foreign.IsAllowed);
        Assert.False(unknownKind.IsAllowed);
        Assert.False(unnamed.IsAllowed);
    }

    [Theory]
    [InlineData(SaveCertificateTool.TheName)]
    [InlineData(SetCertificateStatusTool.TheName)]
    [InlineData(DeleteCertificateTool.TheName)]
    public async Task AToolThatNamesACertificate_WorksForThePeopleTheCallerManages(string toolName)
    {
        // Arrange
        using var services = CreateServices();

        // Act
        var own = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["certificateId"] = "ana-certificate" });
        var foreign = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["certificateId"] = "ben-certificate" });
        var missing = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["certificateId"] = "missing" });
        var namedPerson = await AIToolAccessTestServices.DecideAsync(toolName, services, new()
        {
            ["certificateId"] = "ben-certificate",
            ["subjectKind"] = "Staff",
            ["subjectId"] = "ana",
        });

        // Assert
        Assert.True(own.IsAllowed);
        Assert.False(foreign.IsAllowed);
        Assert.False(missing.IsAllowed);
        Assert.False(namedPerson.IsAllowed);
        Assert.Equal(foreign.Reason, missing.Reason);
    }

    [Theory]
    [InlineData(SaveSkillAssignmentTool.TheName)]
    [InlineData(SaveCertificateTool.TheName)]
    [InlineData(SetCertificateStatusTool.TheName)]
    [InlineData(DeleteCertificateTool.TheName)]
    public async Task EveryTool_NeedsThePermissionToAssignSkills(string toolName)
    {
        // Arrange
        using var services = CreateServices(mayAssignSkills: false);

        // Act
        var byPerson = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["subjectKind"] = "Staff", ["subjectId"] = "ana" });
        var byCertificate = await AIToolAccessTestServices.DecideAsync(toolName, services, new() { ["certificateId"] = "ana-certificate" });

        // Assert
        Assert.False(byPerson.IsAllowed);
        Assert.False(byCertificate.IsAllowed);
    }

    private static ServiceProvider CreateServices(bool mayAssignSkills = true)
    {
        var records = new Mock<ICertificationRecordService>();
        records.Setup(service => service.FindByIdAsync("ana-certificate", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CertificationRecord { ItemId = "ana-certificate", SubjectKind = SkillSubjectKind.Staff, SubjectId = "ana" });
        records.Setup(service => service.FindByIdAsync("ben-certificate", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CertificationRecord { ItemId = "ben-certificate", SubjectKind = SkillSubjectKind.Staff, SubjectId = "ben" });

        var services = AgentToolTestContext.CreateServices(authorize: (permission, _) => mayAssignSkills && permission == SkillsPermissions.AssignSkills);

        services.AddSingleton(records.Object);
        services.AddSingleton(CreateProvider(SkillSubjectKind.Staff, id => id == "ana"));
        services.AddSingleton(CreateProvider(SkillSubjectKind.User, _ => true));

        return services.BuildServiceProvider();
    }

    private static ISkillSubjectProvider CreateProvider(string kind, Func<string, bool> canManage)
    {
        var provider = new Mock<ISkillSubjectProvider>();
        provider.SetupGet(item => item.Kind).Returns(kind);
        provider.Setup(item => item.CanManageAsync(It.IsAny<ClaimsPrincipal>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((ClaimsPrincipal _, string id, CancellationToken _) => Task.FromResult(canManage(id)));

        return provider.Object;
    }
}
