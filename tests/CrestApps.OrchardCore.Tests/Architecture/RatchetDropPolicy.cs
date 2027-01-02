namespace CrestApps.OrchardCore.Tests.Architecture;

/// <summary>
/// What a ratchet does when an offender shrinks or is gone. Growth and new offenders fail whatever this says.
/// </summary>
internal enum RatchetDropPolicy
{
    /// <summary>
    /// The test fails everywhere until the allowlist is lowered. Two pull requests that each shrink one offender by the
    /// same amount merge without a conflict and fail together.
    /// </summary>
    Fail,

    /// <summary>
    /// The test passes with a warning that names the command which lowers the allowlists. Until it runs, an offender may
    /// grow back to the number recorded, never past it.
    /// </summary>
    Warn,

    /// <summary>
    /// As <see cref="Warn"/>, except that the test fails in the build of the main branch, after the merge.
    /// </summary>
    FailOnMain,
}
