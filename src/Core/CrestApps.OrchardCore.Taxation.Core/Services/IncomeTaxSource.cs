using System.Text.Json;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// An official document the figures of shipped income tax rules were read from.
/// </summary>
/// <param name="Id">The id rules name it by.</param>
/// <param name="Agency">The agency that published it.</param>
/// <param name="Title">Its title.</param>
/// <param name="Edition">Its edition, or <see langword="null"/>.</param>
/// <param name="Url">Its address, or <see langword="null"/>.</param>
public sealed record IncomeTaxSource(string Id, string Agency, string Title, string Edition, string Url);
