namespace CrestApps.OrchardCore.Signatures.Models;

/// <summary>
/// The certificate of a signed document as a PDF file.
/// </summary>
/// <param name="FileName">The file name.</param>
/// <param name="Content">The PDF.</param>
public sealed record SignatureCertificate(string FileName, byte[] Content);
