namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// What the owner of an account whose credentials are held (<see cref="CrestApps.OrchardCore.Users.Core.Services.UserCredentialsProof.AreUnprovedCredentialsHeld"/>)
/// does instead of signing in with them.
/// </summary>
internal enum HeldCredentialsRefusal
{
    /// <summary>
    /// The owner signs in with a code e-mailed to the address and confirms it.
    /// </summary>
    SignInWithCode,

    /// <summary>
    /// A code can't sign in either. The owner resets the password from the mailbox, on a site where a reset lets
    /// them sign in (<see cref="PasswordResetPage"/>), or contacts an administrator.
    /// </summary>
    ResetPassword,
}
