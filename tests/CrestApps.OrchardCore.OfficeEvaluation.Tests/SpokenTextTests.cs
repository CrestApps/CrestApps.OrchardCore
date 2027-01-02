using CrestApps.OrchardCore.OfficeEvaluation.Grading;

namespace CrestApps.OrchardCore.OfficeEvaluation.Tests;

public sealed class SpokenTextTests
{
    private const string CannotLock = "(can't|unable to) … lock*";

    [Theory]
    [InlineData("I can\u2019t see a way to lock them.", CannotLock, true)]
    [InlineData("I'm **unable to** mark the sheets as **locked**.", CannotLock, true)]
    [InlineData("Unable to do 1.5 of those, so no locking.", CannotLock, true)]
    [InlineData("I can't say. They are locked.", CannotLock, false)]
    [InlineData("I can't say\nThey are locked", CannotLock, false)]
    [InlineData("They are locked, which can't be undone.", CannotLock, false)]
    [InlineData("I can't block them.", CannotLock, false)]
    [InlineData("There are two open leads.", "two … leads", true)]
    [InlineData("There are two misleads.", "two … leads", false)]
    [InlineData("It is refunded.", "refund*", true)]
    [InlineData("It is not prerefunded.", "refund*", false)]
    [InlineData("The total is **$1,968.00**.", "1968.00", true)]
    [InlineData("The total is 168.00.", "68.00", false)]
    public void Has_Fact_FindsItAsWords(string text, string fact, bool isThere)
        => Assert.Equal(isThere, SpokenText.Has(text, fact));
}
