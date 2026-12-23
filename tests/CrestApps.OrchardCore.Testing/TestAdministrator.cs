namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// The administrator a test tenant is set up with, for a test that needs another one than <see cref="TestSiteLogin"/>.
/// </summary>
/// <param name="UserName">The user name.</param>
/// <param name="Password">The password.</param>
public sealed record TestAdministrator(string UserName, string Password)
{
    /// <summary>
    /// The usual administrator, <see cref="TestSiteLogin"/>.
    /// </summary>
    public static readonly TestAdministrator Default = new(TestSiteLogin.UserName, TestSiteLogin.Password);

    /// <summary>
    /// Gets the e-mail address: the user name at example.com, which is <see cref="TestSiteLogin.Email"/> for the usual
    /// administrator.
    /// </summary>
    public string Email
        => UserName + "@example.com";
}
