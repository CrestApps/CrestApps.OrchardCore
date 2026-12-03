using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Managements.Services;
using CrestApps.OrchardCore.Tests.Doubles;

namespace CrestApps.OrchardCore.Tests.Modules.Omnichannel.Managements;

/// <summary>
/// Which dispositions an activity may be completed with, which moved from <c>OmnichannelActivityDisplayDriver</c> into
/// <see cref="SubjectDispositionRules"/>. These pin what the activity editor did before the move: a disposition that a
/// subject action of the activity's subject (any case) is set up for, or the disposition the activity already has, is
/// found; any other is refused, so the editor shows its error and completes nothing.
/// </summary>
public sealed class SubjectDispositionRulesTests
{
    private readonly InMemoryCatalog<SubjectAction> _actions = new();
    private readonly InMemoryCatalog<OmnichannelDisposition> _dispositions = new();

    public SubjectDispositionRulesTests()
    {
        _actions.Entries.AddRange(
        [
            new SubjectAction { ItemId = "action-1", SubjectContentType = "SalesLead", DispositionId = "interested" },
            new SubjectAction { ItemId = "action-2", SubjectContentType = "SALESLEAD", DispositionId = "callback" },
            new SubjectAction { ItemId = "action-3", SubjectContentType = "SalesLead", DispositionId = null },
            new SubjectAction { ItemId = "action-4", SubjectContentType = "SupportCase", DispositionId = "resolved" },
        ]);

        _dispositions.Entries.AddRange(
        [
            new OmnichannelDisposition { ItemId = "interested", Name = "Interested" },
            new OmnichannelDisposition { ItemId = "callback", Name = "Call back" },
            new OmnichannelDisposition { ItemId = "resolved", Name = "Resolved" },
            new OmnichannelDisposition { ItemId = "wrong-number", Name = "Wrong number" },
        ]);
    }

    /// <summary>
    /// A disposition a subject action of the activity's subject is set up for is found, whatever the subject's case.
    /// </summary>
    [Theory]
    [InlineData("interested")]
    [InlineData("callback")]
    public async Task FindAllowedAsync_WhenASubjectActionUsesTheDisposition_FindsIt(string dispositionId)
    {
        // Arrange
        var activity = new OmnichannelActivity { SubjectContentType = "SalesLead" };

        // Act
        var disposition = await SubjectDispositionRules.FindAllowedAsync(_actions, _dispositions, activity, dispositionId);

        // Assert
        Assert.Equal(dispositionId, disposition?.ItemId);
    }

    /// <summary>
    /// The disposition the activity already has is allowed, even when no subject action uses it.
    /// </summary>
    [Fact]
    public async Task FindAllowedAsync_WhenTheActivityAlreadyHasTheDisposition_FindsIt()
    {
        // Arrange
        var activity = new OmnichannelActivity { SubjectContentType = "SalesLead", DispositionId = "wrong-number" };

        // Act
        var disposition = await SubjectDispositionRules.FindAllowedAsync(_actions, _dispositions, activity, "wrong-number");

        // Assert
        Assert.Equal("wrong-number", disposition?.ItemId);
    }

    /// <summary>
    /// A disposition of another subject's actions, or one no action uses, is refused.
    /// </summary>
    [Theory]
    [InlineData("resolved")]
    [InlineData("wrong-number")]
    [InlineData("missing")]
    [InlineData(null)]
    public async Task FindAllowedAsync_WhenTheDispositionIsNotAllowed_FindsNothing(string dispositionId)
    {
        // Arrange
        var activity = new OmnichannelActivity { SubjectContentType = "SalesLead" };

        // Act
        var disposition = await SubjectDispositionRules.FindAllowedAsync(_actions, _dispositions, activity, dispositionId);

        // Assert
        Assert.Null(disposition);
    }
}
