namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Models;

/// <summary>
/// One record of a registry file.
/// </summary>
/// <param name="Number">The number in E.164 format.</param>
/// <param name="AreaCode">Its area code.</param>
/// <param name="IsRemoved">Whether the number left the registry.</param>
public readonly record struct RegistryFileLine(string Number, string AreaCode, bool IsRemoved);
