namespace CrestApps.OrchardCore.Users.Services;

/// <summary>
/// Whether an account's held credentials (<see cref="CrestApps.OrchardCore.Users.Core.Services.UserCredentialsProof.AreUnprovedCredentialsHeld"/>)
/// may sign in, and what its owner does instead.
/// </summary>
internal enum HeldCredentialsRefusal
{
    /// <summary>
    /// They may sign in: they are not held, or nothing else would let the owner in.
    /// </summary>
    None,

    /// <summary>
    /// They may not. The owner signs in with a code e-mailed to the address and confirms it.
    /// </summary>
    SignInWithCode,

    /// <summary>
    /// They may not, and a code can't sign in either. The owner resets the password from the mailbox, or asks an administrator.
    /// </summary>
    ResetPassword,
}
