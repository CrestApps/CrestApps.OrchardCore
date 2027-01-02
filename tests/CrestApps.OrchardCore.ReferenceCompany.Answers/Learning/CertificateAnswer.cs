namespace CrestApps.OrchardCore.ReferenceCompany;

/// <summary>
/// How a certificate stands.
/// </summary>
/// <param name="Key">The key of the certificate.</param>
/// <param name="Person">The key of the person who holds it.</param>
/// <param name="Certification">The key of what it certifies.</param>
/// <param name="State">Valid, Expired, Pending for one that nobody checked yet, or Revoked.</param>
/// <param name="ExpiresOn">The last day it is valid.</param>
/// <param name="IsRenewed">Whether a newer one took its place.</param>
public sealed record CertificateAnswer(string Key, string Person, string Certification, string State, DateOnly ExpiresOn, bool IsRenewed);
