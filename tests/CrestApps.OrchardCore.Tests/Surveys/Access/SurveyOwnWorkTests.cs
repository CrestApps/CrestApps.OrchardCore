using System.Security.Claims;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Tests.Surveys.Access;

public sealed class SurveyOwnWorkTests
{
    [Fact]
    public void IsOwn_ACallerKnownOnlyByTheSubjectClaim_StillOwnsTheirResponse()
    {
        // Arrange: an API token that carries only "sub", the id every other Surveys check reads (SurveyUserIds).
        var caller = new ClaimsPrincipal(new ClaimsIdentity([new Claim(SurveyUserIds.SubjectClaimType, "u1")], "Bearer"));
        var response = new SurveyResponse { ItemId = "r1", UserId = "u1" };

        // Act
        var own = SurveyOwnWork.IsOwn(caller, response);

        // Assert: nobody grades their own work, whichever claim names them.
        Assert.True(own);
        Assert.Equal("u1", SurveyOwnWork.UserIdOf(caller));
    }

    [Fact]
    public void IsOwn_SomeoneElsesResponse_IsNotOwn()
    {
        // Arrange
        var caller = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "u2")], "Cookies"));
        var response = new SurveyResponse { ItemId = "r1", UserId = "u1" };

        // Act
        var own = SurveyOwnWork.IsOwn(caller, response);

        // Assert
        Assert.False(own);
    }
}
