using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.TenantHierarchy.ViewModels;

/// <summary>
/// The page where the invited first administrator of a site sets a password.
/// </summary>
public class SiteAdministratorViewModel
{
    /// <summary>
    /// Gets or sets the password.
    /// </summary>
    [DataType(DataType.Password)]
    public string Password { get; set; }

    /// <summary>
    /// Gets or sets the password again.
    /// </summary>
    [DataType(DataType.Password)]
    public string PasswordConfirmation { get; set; }

    /// <summary>
    /// Gets or sets the token of the link.
    /// </summary>
    [BindNever]
    public string Token { get; set; }

    /// <summary>
    /// Gets or sets the name of the site.
    /// </summary>
    [BindNever]
    public string SiteName { get; set; }

    /// <summary>
    /// Gets or sets the name the person signs in with, or <see langword="null"/> when the link doesn't work.
    /// </summary>
    [BindNever]
    public string UserName { get; set; }
}
