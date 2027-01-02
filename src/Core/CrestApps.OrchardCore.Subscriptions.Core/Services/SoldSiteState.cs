namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// What an earlier attempt of a provisioning job left under the name of its site.
/// </summary>
internal enum SoldSiteState
{
    /// <summary>
    /// No tenant the job saved is set up: there is none, its setup failed or is still running, or the name is another's.
    /// </summary>
    NotSetUp,

    /// <summary>
    /// The job's own setup finished the site, which was not recorded on the job.
    /// </summary>
    CreatedByJob,

    /// <summary>
    /// The job's own setup finished the site, and it was disabled since. Nothing shows that billing did it, which can be
    /// lost when the process stops.
    /// </summary>
    Disabled,

    /// <summary>
    /// The site the job saved is set up, and nothing shows who finished it: a person can, in the setup wizard, after a
    /// setup of the job failed.
    /// </summary>
    Unproven,

    /// <summary>
    /// A child tenant of this parent, set up by this job, whose administrator was not invited yet: nobody can sign in to it.
    /// </summary>
    NotInvited,
}
