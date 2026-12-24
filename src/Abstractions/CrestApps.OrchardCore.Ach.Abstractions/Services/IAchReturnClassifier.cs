using CrestApps.OrchardCore.Ach.Models;

namespace CrestApps.OrchardCore.Ach.Services;

/// <summary>
/// Tells what a return code means for the originator.
/// </summary>
public interface IAchReturnClassifier
{
    /// <summary>
    /// Classifies a return code: R01 and R09 are retried at most twice; R02, R03 and R04 make the account unusable;
    /// R05, R07, R10, R11 and R29 revoke the authorization and need a review; any other code is recorded for a person
    /// to look at.
    /// </summary>
    /// <param name="returnCode">The return reason code, such as R01.</param>
    /// <returns>The classification.</returns>
    AchReturnClassification Classify(string returnCode);
}
