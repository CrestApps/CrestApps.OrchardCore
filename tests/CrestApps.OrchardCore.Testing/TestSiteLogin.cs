namespace CrestApps.OrchardCore.Testing;

/// <summary>
/// The administrator every test site and tenant is set up with, the login every local test site uses.
/// </summary>
public static class TestSiteLogin
{
    /// <summary>
    /// The administrator's user name.
    /// </summary>
    public const string UserName = "admin";

    /// <summary>
    /// The administrator's password, also the password of every user a test creates.
    /// </summary>
    public const string Password = "Password1!";

    /// <summary>
    /// The administrator's e-mail address.
    /// </summary>
    public const string Email = "admin@example.com";
}
