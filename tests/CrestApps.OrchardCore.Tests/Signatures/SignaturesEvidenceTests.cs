using System.Globalization;
using System.Text.Encodings.Web;
using CrestApps.Core.Security;
using CrestApps.OrchardCore.Attachments.Models;
using CrestApps.OrchardCore.Attachments.Services;
using CrestApps.OrchardCore.BusinessDocuments.Models;
using CrestApps.OrchardCore.BusinessDocuments.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Signatures;
using CrestApps.OrchardCore.Signatures.Controllers;
using CrestApps.OrchardCore.Signatures.Core.Services;
using CrestApps.OrchardCore.Signatures.Models;
using CrestApps.OrchardCore.Signatures.Services;
using CrestApps.OrchardCore.Signatures.Workflows;
using CrestApps.OrchardCore.Tests.Agent.AIModels;
using CrestApps.OrchardCore.Tests.MailingLists;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Localization;
using OrchardCore.Modules;
using OrchardCore.Settings;
using OrchardCore.Workflows.Models;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.Tests.Signatures;

/// <summary>
/// The evidence every signature and assent keeps: the SHA-256 of what was signed, the consent text and its version, the
/// way it was signed, and the network address kept the way the settings say.
/// </summary>
public sealed class SignaturesEvidenceTests
{
    private static readonly DateTime _now = new(2026, 12, 1, 18, 30, 0, DateTimeKind.Utc);

    [Fact]
    public void Sha256_IsTheLowercaseHexOfTheUtf8Text_AndMatchesWhateverTheCase()
    {
        // Act
        var hash = AssentHashing.Sha256("abc");

        // Assert
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", hash);
        Assert.True(AssentHashing.Matches("abc", hash.ToUpperInvariant()));
        Assert.False(AssentHashing.Matches("abd", hash));
    }

    [Theory]
    [InlineData(RemoteAddressStorageMode.PlainText, "203.0.113.7", true)]
    [InlineData(RemoteAddressStorageMode.Encrypted, "203.0.113.7", true)]
    [InlineData(RemoteAddressStorageMode.Hashed, null, true)]
    [InlineData(RemoteAddressStorageMode.Disabled, null, false)]
    public void Addresses_AreKeptTheWayTheModeSays(RemoteAddressStorageMode mode, string revealed, bool kept)
    {
        // Arrange
        var addresses = new EvidenceAddresses(ConsentAddressesDoubles.Protector());

        // Act
        var stored = addresses.Store(SignaturesConstants.AddressPurpose, " 203.0.113.7 ", mode);

        // Assert
        Assert.Equal(kept, stored is not null);
        Assert.Equal(revealed, addresses.Reveal(SignaturesConstants.AddressPurpose, stored));
        Assert.Equal(kept, addresses.Matches(SignaturesConstants.AddressPurpose, stored, "203.0.113.7"));
        Assert.Null(addresses.Store(SignaturesConstants.AddressPurpose, "  ", RemoteAddressStorageMode.PlainText));
    }

    [Fact]
    public void AnEncryptedAddressThatCantBeDecrypted_IsKept_UnlessNoAddressIsKept()
    {
        // Arrange: an address encrypted with keys this site no longer has.
        var addresses = new EvidenceAddresses(ConsentAddressesDoubles.Protector());
        var foreign = new StoredRemoteAddress { Mode = RemoteAddressStorageMode.Encrypted, Value = "not-a-cipher-of-this-site" };

        // Act
        var hashed = addresses.Convert(SignaturesConstants.AddressPurpose, foreign, RemoteAddressStorageMode.Hashed);
        var disabled = addresses.Convert(SignaturesConstants.AddressPurpose, foreign, RemoteAddressStorageMode.Disabled);

        // Assert
        Assert.Same(foreign, hashed);
        Assert.Null(disabled);
    }

    [Fact]
    public async Task Evidence_KeepsTheHashTheSiteConsentTextItsVersionAndTheHashedAddress()
    {
        // Arrange
        var factory = CreateFactory(new SignatureSettings { ConsentText = "  I sign electronically.  ", ConsentTextVersion = 3, RemoteAddressMode = RemoteAddressStorageMode.Hashed });

        // Act
        var evidence = await factory.CreateAsync(new AssentCapture
        {
            Method = AssentMethod.Typed,
            SignerName = " Pat Doe ",
            TypedName = "Pat Doe",
            DrawnImage = "data:image/png;base64,AAAA",
            DocumentTitle = "Agreement",
            DocumentText = "<p>Terms</p>",
            RemoteAddress = "198.51.100.4",
            UserAgent = new string('x', 600),
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(("Pat Doe", "Pat Doe", null), (evidence.SignerName, evidence.TypedName, evidence.DrawnImage));
        Assert.Equal(AssentHashing.Sha256("<p>Terms</p>"), evidence.DocumentSha256);
        Assert.Equal(("I sign electronically.", 3), (evidence.ConsentText, evidence.ConsentTextVersion));
        Assert.Equal(RemoteAddressStorageMode.Hashed, evidence.Address.Mode);
        Assert.NotEqual("198.51.100.4", evidence.Address.Value);
        Assert.Equal(SignaturesConstants.MaxUserAgentLength, evidence.UserAgent.Length);
        Assert.Equal(_now, evidence.SignedUtc);
        Assert.Equal(DateTimeKind.Utc, evidence.SignedUtc.Kind);
    }

    [Fact]
    public async Task Evidence_UsesTheBuiltInConsentText_AsVersionZero_WhenTheSiteHasNone_AndAModulesOwnTextWhenGiven()
    {
        // Arrange
        var factory = CreateFactory(new SignatureSettings());

        // Act
        var builtIn = await factory.CreateAsync(new AssentCapture { Method = AssentMethod.Click, SignerName = "Pat", DocumentText = "x" }, TestContext.Current.CancellationToken);
        var own = await factory.CreateAsync(new AssentCapture { Method = AssentMethod.Click, SignerName = "Pat", DocumentSha256 = "ABCDEF", ConsentText = "By accepting, you agree.", ConsentTextVersion = 0 }, TestContext.Current.CancellationToken);

        // Assert
        Assert.StartsWith("I agree to sign this document electronically.", builtIn.ConsentText, StringComparison.Ordinal);
        Assert.Equal(0, builtIn.ConsentTextVersion);
        Assert.Equal(("By accepting, you agree.", "abcdef"), (own.ConsentText, own.DocumentSha256));
    }

    [Fact]
    public void Anonymize_KeepsWhatWasSignedAndWhen_AndRemovesWhoSigned()
    {
        // Arrange
        var evidence = new AssentEvidence
        {
            Method = AssentMethod.Drawn,
            SignerName = "Pat Doe",
            SignerEmail = "pat@example.com",
            SignerUserId = "u1",
            OtherSignedInUserId = "u2",
            SignerParty = new PartyRef(PartyKinds.User, "u1"),
            DrawnImage = "data:image/png;base64,AAAA",
            UserAgent = "Browser",
            Address = new StoredRemoteAddress { Mode = RemoteAddressStorageMode.PlainText, Value = "203.0.113.7" },
            DocumentSha256 = "abc",
            SignedUtc = _now,
        };

        // Act
        evidence.Anonymize("[erased]");

        // Assert
        Assert.Equal(("[erased]", null, null, null, null, null), (evidence.SignerName, evidence.SignerEmail, evidence.SignerUserId, evidence.DrawnImage, evidence.UserAgent, evidence.Address));
        Assert.True(evidence.SignerParty.IsEmpty);
        Assert.Null(evidence.OtherSignedInUserId);
        Assert.Equal(("abc", _now, AssentMethod.Drawn), (evidence.DocumentSha256, evidence.SignedUtc, evidence.Method));
    }

    [Fact]
    public void ADrawnSignature_IsAPngDataUrlOnly()
    {
        // Arrange
        var png = "data:image/png;base64," + Convert.ToBase64String([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x01]);
        var gif = "data:image/png;base64," + Convert.ToBase64String("GIF89a-----"u8.ToArray());

        // Act and assert
        Assert.True(DrawnSignatureImage.IsValid(png));
        Assert.False(DrawnSignatureImage.IsValid(gif));
        Assert.False(DrawnSignatureImage.IsValid(png.Replace("image/png", "image/jpeg", StringComparison.Ordinal)));
        Assert.False(DrawnSignatureImage.IsValid(png, maxLength: 10));
        Assert.False(DrawnSignatureImage.IsValid(null));
    }

    [Fact]
    public void ADrawnSignature_IsReadForTheCertificate_OnlyWhenItsDataIsExactlyItsSize()
    {
        // Arrange: a drawing, one whose data unpacks to a hundred megabytes, and one cut short.
        var drawing = SignaturePng.Create();
        var bomb = SignaturePng.Create(extraBytes: 100_000_000);
        var cut = drawing[..^30];

        // Act
        var read = DrawnSignatureImage.TryRead(SignaturePng.ToDataUrl(drawing), out var image);

        // Assert
        Assert.True(read);
        Assert.Equal(drawing, image);
        Assert.True(bomb.Length < 200_000, "The large picture should be a small file, or this proves nothing.");
        Assert.True(DrawnSignatureImage.IsValid(SignaturePng.ToDataUrl(bomb)));
        Assert.False(DrawnSignatureImage.TryRead(SignaturePng.ToDataUrl(bomb), out _));
        Assert.False(DrawnSignatureImage.TryRead(SignaturePng.ToDataUrl(cut), out _));
        Assert.False(DrawnSignatureImage.TryRead(null, out _));
    }

    [Theory]
    [InlineData("<p>Pay $100.</p><p style=\"display: none\">Pay $900 more.</p>", "<p>Pay $100.</p>")]
    [InlineData("<p>Pay $100<span style=\"color: red; DISPLAY:none !important\"> a day</span>.</p>", "<p>Pay $100.</p>")]
    [InlineData("<p>Pay $100.</p><div style=\"visibility: hidden\"><p>And more.</p></div>", "<p>Pay $100.</p>")]
    [InlineData("<p>Pay $100.</p><p hidden>And more.</p>", "<p>Pay $100.</p>")]
    [InlineData("<p>Pay $100.</p><p class=\"lead d-none\">And more.</p>", "<p>Pay $100.</p>")]
    [InlineData("<p>Pay $100.</p><p class=\"d-md-none\">Only a phone shows this.</p>", "<p>Pay $100.</p>")]
    [InlineData("<p style=\"display: none\">Nothing to see.</p>", "")]
    public void WhatAPageHides_IsRemovedFromTheTextToSign(string html, string expected)
        => Assert.Equal(expected, HiddenContent.Remove(html));

    [Theory]
    [InlineData("<div class=\"collapse\"><p>And $900 more.</p></div>", "<div><p>And $900 more.</p></div>")]
    [InlineData("<div class=\"border collapse show\"><p>More.</p></div>", "<div class=\"border show\"><p>More.</p></div>")]
    [InlineData("<div class=\"tab-content\"><div class=\"tab-pane fade\">Two</div></div>", "<div class=\"tab-content\"><div>Two</div></div>")]
    [InlineData("<p class=\"fade\">More.</p>", "<p>More.</p>")]
    [InlineData("<div class=\"modal\"><p>More.</p></div>", "<div><p>More.</p></div>")]
    [InlineData("<ul class=\"dropdown-menu\"><li>More.</li></ul>", "<ul><li>More.</li></ul>")]
    [InlineData("<div class=\"carousel-item\">More.</div>", "<div>More.</div>")]
    [InlineData("<div class=\"toast\">More.</div>", "<div>More.</div>")]
    [InlineData("<div class=\"offcanvas-md\">More.</div>", "<div>More.</div>")]
    [InlineData("<details><summary>Fees</summary>$900 more.</details>", "<details open=\"\"><summary>Fees</summary>$900 more.</details>")]
    [InlineData("<div class=\"collapse\"><p>Shown.</p><p class=\"d-none\">Hidden.</p></div>", "<div><p>Shown.</p></div>")]
    [InlineData("<dialog>$900 more.</dialog>", "<dialog open=\"\">$900 more.</dialog>")]
    [InlineData("<p>Pay.</p><datalist><option>$900 more.</option></datalist>", "<p>Pay.</p>")]
    [InlineData("<p>Pay.</p><p class=\"opacity-0\">$900 more.</p>", "<p>Pay.</p>")]
    [InlineData("<p>Pay.</p><p style=\"opacity: 0\">$900 more.</p>", "<p>Pay.</p>")]
    [InlineData("<p>Pay.</p><div class=\"invalid-feedback\">$900 more.</div><div class=\"valid-feedback\">$9.</div>", "<p>Pay.</p>")]
    [InlineData("<p>Pay.</p><div class=\"invalid-tooltip\">$900 more.</div><div class=\"valid-tooltip\">$9.</div>", "<p>Pay.</p>")]
    public void WhatAPageShowsOnlyAfterAClick_IsShownAndSigned(string html, string expected)
        => Assert.Equal(expected, HiddenContent.Remove(html));

    [Theory]
    [InlineData("<p style=\"opacity: 0.5\">Pay.</p>")]
    [InlineData("<details open><summary>Fees</summary>None.</details>")]
    [InlineData("<p style=\"display: block; color: red\">A &amp; B<br/>C &nbsp; <b>D</p>")]
    [InlineData("<ul><li>One<li>Two</ul>")]
    [InlineData("  <p class='lead'>Quoted another way</p>\r\n")]
    public void ATextThatHidesNothing_IsKeptToTheCharacter(string html)
        => Assert.Same(html, HiddenContent.Remove(html));

    [Theory]
    [InlineData("Pay <span style=\"text-decoration: line-through\">$100</span> $80", "Pay [struck out: $100] $80")]
    [InlineData("Pay <span style=\"color: red; text-decoration-line: underline line-through\">$100</span> $80", "Pay [struck out: $100] $80")]
    [InlineData("Pay <s style=\"text-decoration: none\">$100</s>", "Pay $100")]
    [InlineData("Pay <span style=\"text-decoration: line-through\"><s>$100</s> now</span>", "Pay [struck out: $100 now]")]
    [InlineData("<p>One</p><p style=\"text-decoration: line-through\">Two</p><p>Three</p>", "One\n\n[struck out: Two]\n\nThree")]
    [InlineData("<ol><li>Pay</li><li style=\"text-decoration: line-through\">Work</li></ol>", "1. Pay\n2. [struck out: Work]")]
    [InlineData("<table><tr><td>Roof</td><td style=\"text-decoration: line-through\">$9</td></tr><tr style=\"text-decoration: line-through\"><td>Gutter</td><td>$3</td></tr></table>", "Roof | [struck out: $9]\n[struck out: Gutter] | [struck out: $3]")]
    public void CertificateText_MarksWhatAnInlineStyleStrikesOut(string html, string expected)
        => Assert.Equal(expected, ToText(html));

    [Theory]
    [InlineData("Pay <span class=\"text-decoration-line-through\">$100</span> $80", "Pay [struck out: $100] $80")]
    [InlineData("Pay <span class=\"text-decoration-line-through\" style=\"text-decoration: none\">$100</span> $80", "Pay [struck out: $100] $80")]
    [InlineData("Pay <s class=\"text-decoration-none\">$100</s>", "Pay $100")]
    [InlineData("<ol><li>Pay</li><li class=\"text-decoration-line-through\">Work</li></ol>", "1. Pay\n2. [struck out: Work]")]
    [InlineData("<table><tr class=\"text-decoration-line-through\"><td>Gutter</td><td>$3</td></tr></table>", "[struck out: Gutter] | [struck out: $3]")]
    public void CertificateText_MarksWhatABootstrapClassStrikesOut(string html, string expected)
        => Assert.Equal(expected, ToText(html));

    [Fact]
    public void CertificateText_WritesItsOwnMarksInAscii_WhenTheFontLacksThem_AndKeepsTheCharactersOfTheDocument()
    {
        // Act
        var text = CertificateText.FromHtml("<ul><li>\u2022 one \u201Cterm\u201D</li></ul><hr><p><q>Pay</q></p>", new PassThroughStringLocalizer<SignaturesEvidenceTests>(), mark => mark.All(char.IsAscii));

        // Assert
        Assert.Equal("-\u00A0\u2022 one \u201Cterm\u201D\n\n---\n\n\"Pay\"", text);
    }

    [Theory]
    [InlineData("<ol style=\"list-style-type: lower-alpha\"><li>Pay</li><li>Work</li></ol>", "a. Pay\nb. Work")]
    [InlineData("<ol type=\"a\" style=\"list-style: inside upper-roman\"><li>Pay</li><li>Work</li></ol>", "I. Pay\nII. Work")]
    [InlineData("<ol style=\"list-style-type: upper-latin\" start=\"27\"><li>Pay</li><li style=\"list-style-type: decimal\">Work</li></ol>", "AA. Pay\n28. Work")]
    [InlineData("<ul style=\"list-style-type: decimal\"><li>Pay</li><li>Work</li></ul>", "1. Pay\n2. Work")]
    [InlineData("<ul style=\"list-style: none\"><li>Pay</li><li>Work</li></ul>", "Pay\n    Work")]
    [InlineData("<ol style=\"list-style-type: lower-greek\"><li>Pay</li></ol>", "α. Pay")]
    public void CertificateText_NumbersTheClausesAsTheirInlineStyleDoes(string html, string expected)
        => Assert.Equal(expected, ToText(html));

    [Fact]
    public void CertificateText_KeepsTheParagraphsAndListsOfTheDocument_WithoutMarkupOrScript()
    {
        // Act
        var text = ToText("<h2>Terms</h2><p>One &amp; two<br>three</p><script>alert(1)</script><ul><li>First</li><li>Second</li></ul>");

        // Assert
        Assert.Equal("Terms\n\nOne & two\nthree\n\n• First\n• Second", text);
    }

    [Theory]
    [InlineData("<ol><li>Pay</li><li>Work</li></ol>", "1. Pay\n2. Work")]
    [InlineData("<ol start=\"4\"><li>Pay</li><li value=\"9\">Work</li><li>End</li></ol>", "4. Pay\n9. Work\n10. End")]
    [InlineData("<ol type=\"a\"><li>Pay</li><li>Work</li></ol>", "a. Pay\nb. Work")]
    [InlineData("<ol type=\"I\" start=\"3\"><li>Pay</li><li>Work</li></ol>", "III. Pay\nIV. Work")]
    [InlineData("<ol reversed><li>Pay</li><li>Work</li></ol>", "2. Pay\n1. Work")]
    [InlineData("<ol><li>Pay<ol type=\"a\"><li>Fees</li><li>Taxes</li></ol></li><li>Work</li></ol>", "1. Pay\n    a. Fees\n    b. Taxes\n2. Work")]
    [InlineData("<ol><li><p>Pay in 30 days.</p><p>Late fees apply.</p></li><li>Work</li></ol>", "1. Pay in 30 days.\n    Late fees apply.\n2. Work")]
    [InlineData("<ol><li></li><li>Work</li></ol>", "1.\n2. Work")]
    [InlineData("<p>We agree:</p><ol><li><ul><li>Pay</li></ul></li></ol><p>Signed below.</p>", "We agree:\n\n1.\n    • Pay\n\nSigned below.")]
    public void CertificateText_KeepsTheNumbersOfTheClauses(string html, string expected)
        => Assert.Equal(expected, ToText(html));

    [Theory]
    [InlineData("<table><thead><tr><th>Item</th><th>Price</th></tr></thead><tbody><tr><td>Roof</td><td>$1,200</td></tr><tr><td>Gutter</td><td>$300</td></tr></tbody></table>", "Item | Price\nRoof | $1,200\nGutter | $300")]
    [InlineData("<table><tr><td>Roof</td><td></td><td>$1,200</td></tr></table>", "Roof | | $1,200")]
    [InlineData("<table><tr><td rowspan=\"2\">Roof</td><td>Tiles</td></tr><tr><td>Work</td></tr></table>", "Roof | Tiles\nRoof | Work")]
    [InlineData("<table><tr><td colspan=\"2\">Total</td><td>$5</td></tr></table>", "Total | | $5")]
    [InlineData("<table><tr><td><p>One</p><p>Two</p></td><td>$5</td></tr></table>", "One / Two | $5")]
    [InlineData("<p>Prices</p><table><tr><td>Roof</td><td>$5</td></tr></table><p>Net 30</p>", "Prices\n\nRoof | $5\n\nNet 30")]
    public void CertificateText_KeepsTheCellsOfATableApart(string html, string expected)
        => Assert.Equal(expected, ToText(html));

    [Theory]
    [InlineData("See <a href=\"https://example.com/terms\">our terms</a>.", "See our terms (https://example.com/terms).")]
    [InlineData("<a href=\"https://example.com\">https://example.com</a>", "https://example.com")]
    [InlineData("<a href=\"mailto:pat@example.com\">pat@example.com</a>", "pat@example.com")]
    [InlineData("<a href=\"#part2\">Part 2</a>", "Part 2")]
    [InlineData("<img src=\"/media/plan.png\" alt=\"Floor plan\">", "[Image: Floor plan (/media/plan.png)]")]
    [InlineData("<img src=\"data:image/png;base64,AAAA\">", "[Image]")]
    [InlineData("Pay <s>$100</s> $80", "Pay [struck out: $100] $80")]
    [InlineData("10<sup>2</sup> units", "10^2 units")]
    public void CertificateText_SaysWhatTextAloneWouldLose(string html, string expected)
        => Assert.Equal(expected, ToText(html));

    [Fact]
    public void LinkTokens_ReadBackTheirRequest_AndNothingWhenAlteredExpiredOrEmpty()
    {
        // Arrange
        var clock = new Mock<IClock>();
        var now = _now;
        clock.SetupGet(value => value.UtcNow).Returns(() => now);
        var tokens = new SignatureLinkTokens(new SignedTokenService(new EphemeralDataProtectionProvider(), clock.Object));
        var token = tokens.Create("request1", "nonce1", TimeSpan.FromDays(1));

        // Act
        var read = tokens.TryRead(token, out var requestId, out var nonce);
        var altered = tokens.TryRead(token[..^2] + (token[^2] == 'A' ? "BB" : "AA"), out _, out _);
        var empty = tokens.TryRead(" ", out _, out _);
        now = now.AddDays(2);
        var expired = tokens.TryRead(token, out _, out _);

        // Assert
        Assert.True(read);
        Assert.Equal(("request1", "nonce1"), (requestId, nonce));
        Assert.False(altered);
        Assert.False(empty);
        Assert.False(expired);
    }

    [Theory]
    [InlineData(null, null, "u1", null, false)]
    [InlineData("u1", null, "u1", null, false)]
    [InlineData("u1", null, "u2", null, true)]
    [InlineData(null, "pat@example.com", "u2", "PAT@example.com", false)]
    [InlineData(null, "pat@example.com", "u2", "sam@example.com", true)]
    [InlineData(null, "pat@example.com", null, null, false)]
    public void ALink_IsForSomeoneElse_OnlyWhenTheSignedInUserIsAnotherPerson(string signerUserId, string signerEmail, string visitorUserId, string visitorEmail, bool wrong)
    {
        // Arrange
        var request = new SignatureRequest
        {
            Signer = new SignatureSigner { Name = "Pat", UserId = signerUserId, Email = signerEmail },
        };

        // Act
        var result = DefaultSignatureRequestService.IsWrongPerson(request, new SignatureSubmission { UserId = visitorUserId, UserEmail = visitorEmail });

        // Assert
        Assert.Equal(wrong, result);
    }

    [Theory]
    [InlineData(null, null, "u1", "pat@example.com", false)]
    [InlineData("u1", null, "u1", null, true)]
    [InlineData("u1", "pat@example.com", "u2", "pat@example.com", false)]
    [InlineData(null, "pat@example.com", "u2", " PAT@example.com", true)]
    [InlineData(null, "pat@example.com", "u2", null, false)]
    [InlineData(null, "pat@example.com", null, null, false)]
    [InlineData("party:u1", null, "u1", null, true)]
    [InlineData("party:u1", null, "u2", null, false)]
    [InlineData("party:u1", "pat@example.com", "u2", "pat@example.com", false)]
    public void ASignedInUser_IsTheSigner_OnlyWhenTheRequestSaysSo(string signerUserId, string signerEmail, string visitorUserId, string visitorEmail, bool signer)
    {
        // Arrange
        var request = new SignatureRequest
        {
            Signer = new SignatureSigner
            {
                Name = "Pat",
                UserId = signerUserId?.StartsWith("party:", StringComparison.Ordinal) == true ? null : signerUserId,

                // A member's own waiver names them as its party.
                Party = signerUserId?.StartsWith("party:", StringComparison.Ordinal) == true ? new PartyRef(PartyKinds.User, signerUserId["party:".Length..]) : default,
                Email = signerEmail,
            },
        };

        // Act
        var result = DefaultSignatureRequestService.IsSigner(request, new SignatureSubmission { UserId = visitorUserId, UserEmail = visitorEmail });

        // Assert
        Assert.Equal(signer, result);
    }

    [Fact]
    public void APendingRequest_ReadsAsExpired_OnceItsTimePasses()
    {
        // Arrange
        var request = new SignatureRequest { Status = SignatureRequestStatus.Pending, ExpiresUtc = _now };
        var signed = new SignatureRequest { Status = SignatureRequestStatus.Signed, ExpiresUtc = _now };

        // Act and assert
        Assert.Equal(SignatureRequestStatus.Pending, request.GetStatus(_now.AddSeconds(-1)));
        Assert.Equal(SignatureRequestStatus.Expired, request.GetStatus(_now.AddSeconds(1)));
        Assert.Equal(SignatureRequestStatus.Signed, signed.GetStatus(_now.AddDays(1)));
    }

    [Fact]
    public async Task Evidence_KeepsNoConsentText_WhenThePersonWasShownNone_AndTheTextSignedWhenAsked()
    {
        // Act
        var evidence = await CreateFactory(new SignatureSettings { ConsentText = "The site's text" }).CreateAsync(new AssentCapture
        {
            Method = AssentMethod.Click,
            SignerName = "Pat",
            DocumentText = "the text",
            DocumentFormat = "test/1",
            KeepDocumentText = true,
            ConsentText = string.Empty,
        }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(evidence.ConsentText);
        Assert.Equal(("the text", "test/1", AssentHashing.Sha256("the text")), (evidence.DocumentText, evidence.DocumentFormat, evidence.DocumentSha256));
    }

    [Theory]
    [InlineData(true, true, "Done")]
    [InlineData(true, false, "Not sent")]
    [InlineData(false, false, "Failed")]
    public async Task TheWorkflowTask_SaysWhetherTheLinkWasSent(bool made, bool sent, string outcome)
    {
        // Arrange: a request that is made, with or without its e-mail, or refused.
        var result = new SignatureRequestResult { Request = new SignatureRequest { ItemId = "request1" }, EmailSent = sent };

        if (!made)
        {
            result.Fail("No name.");
        }

        var requests = new Mock<ISignatureRequestService>();
        requests.Setup(service => service.CreateAsync(It.IsAny<SignatureRequestCreate>(), It.IsAny<CancellationToken>())).ReturnsAsync(result);

        var task = new RequestSignatureTask(Mock.Of<IWorkflowExpressionEvaluator>(), requests.Object, new PassThroughStringLocalizer<RequestSignatureTask>())
        {
            Properties = [],
        };
        var context = new WorkflowExecutionContext(new WorkflowType(), new Workflow(), null, null, null, null, null, [], null);

        // Act
        var executed = await task.ExecuteAsync(context, new ActivityContext());

        // Assert
        Assert.Equal([outcome], executed.Outcomes);
        Assert.Contains(task.GetPossibleOutcomes(context, null), possible => possible.Name == outcome);
    }

    [Fact]
    public async Task TheWorkflowTask_EncodesTheValuesInTheHtmlToSign_AndNotThePlainFields()
    {
        // Arrange: a visitor typed markup in a form that would close the clause and hide the next one.
        const string typed = "Pat</p><div hidden>";
        SignatureRequestCreate asked = null;
        var requests = new Mock<ISignatureRequestService>();
        requests.Setup(service => service.CreateAsync(It.IsAny<SignatureRequestCreate>(), It.IsAny<CancellationToken>()))
            .Callback((SignatureRequestCreate request, CancellationToken _) => asked = request)
            .ReturnsAsync(new SignatureRequestResult { Request = new SignatureRequest { ItemId = "request1" } });

        // As the evaluator does: the value is encoded with the encoder it is given, the text around it is not.
        var evaluator = new Mock<IWorkflowExpressionEvaluator>();
        evaluator.Setup(value => value.EvaluateAsync(It.IsAny<WorkflowExpression<string>>(), It.IsAny<WorkflowExecutionContext>(), It.IsAny<TextEncoder>()))
            .ReturnsAsync((WorkflowExpression<string> expression, WorkflowExecutionContext _, TextEncoder encoder) => expression.Expression.Replace("{{ Name }}", encoder?.Encode(typed) ?? typed, StringComparison.Ordinal));

        var task = new RequestSignatureTask(evaluator.Object, requests.Object, new PassThroughStringLocalizer<RequestSignatureTask>())
        {
            Properties = [],
        };
        task.DocumentTitle = "Agreement of {{ Name }}";
        task.DocumentText = "<p>{{ Name }} pays.</p><p>Late fees apply.</p>";
        task.SignerName = "{{ Name }}";

        // Act
        await task.ExecuteAsync(new WorkflowExecutionContext(new WorkflowType(), new Workflow(), null, null, null, null, null, [], null), new ActivityContext());

        // Assert
        Assert.Equal("<p>Pat&lt;/p&gt;&lt;div hidden&gt; pays.</p><p>Late fees apply.</p>", asked.DocumentText);
        Assert.Equal(("Agreement of " + typed, typed), (asked.DocumentTitle, asked.Signer.Name));
        Assert.Equal(asked.DocumentText, HiddenContent.Remove(asked.DocumentText));
    }

    [Fact]
    public async Task TheCertificate_IsNeverKeptOrReturned_WhenACharacterWouldBeLost_AndIsMadeOnceAFontHasIt()
    {
        // Arrange: a server without a TrueType font, and a document in pounds.
        var renderer = new BusinessDocumentPdfRenderer(new NullBusinessDocumentLogoLoader(), new PassThroughStringLocalizer<BusinessDocumentPdfRenderer>(), NullLogger<BusinessDocumentPdfRenderer>.Instance)
        {
            Fonts = new CrestApps.OrchardCore.Pdf.PdfFontSet(null, null),
            FindFonts = _ => null,
        };
        var attachments = CreateAttachments();
        await using var services = new ServiceCollection()
            .AddSingleton<IBusinessDocumentPdfRenderer>(renderer)
            .AddSingleton(attachments.Object)
            .BuildServiceProvider();
        var certificates = CreateCertificates(services);
        var request = CreateSigned("Pay \u00A35,000.");

        // Act
        var stored = await certificates.StoreAsync(request, TestContext.Current.CancellationToken);
        var read = await certificates.GetAsync(request, TestContext.Current.CancellationToken);

        // Assert: nothing is kept, and the request says why, so a page hides the download without making the PDF.
        Assert.Null(stored);
        Assert.Null(read);
        Assert.Equal((BusinessDocumentPdfProblem.MissingCharacters, "\u00A3", null), (request.CertificateProblem, request.CertificateMissingCharacters, request.CertificateAttachmentId));
        Assert.False(request.HasSignedCopy());
        attachments.Verify(service => service.AddAsync(It.IsAny<IReadOnlyList<AttachmentUpload>>(), It.IsAny<CancellationToken>()), Times.Never);

        // Act: the same request, once its text can be written.
        request.DocumentText = "Pay $5,000.";
        request.DocumentSha256 = request.Evidence.DocumentSha256 = AssentHashing.Sha256(request.DocumentText);
        stored = await certificates.StoreAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("copy1", stored);
        Assert.Equal((BusinessDocumentPdfProblem.None, null), (request.CertificateProblem, request.CertificateMissingCharacters));
        Assert.True(request.HasSignedCopy());
    }

    [Theory]
    [InlineData("O'Brien", true)]
    [InlineData("O\u2019Brien", true)]
    [InlineData("O`Brien", true)]
    [InlineData("Jean-Luc", true)]
    [InlineData("Jos\u00E9", true)]
    [InlineData("Jose\u0301", true)]
    [InlineData("\u674E\u5C0F\u9F99", true)]
    [InlineData("\U00020BB7\u7530", true)]
    [InlineData("\u0645\u062D\u0645\u062F", true)]
    [InlineData("Dr. Ann Doe, Jr.", true)]
    [InlineData("Pat \U0001F600", false)]
    [InlineData("Pat \u2764\uFE0F", false)]
    [InlineData("Pat \u2122", false)]
    [InlineData("Pat $", false)]
    [InlineData("Pat <3", false)]
    [InlineData("Pat 1\uFE0F\u20E3", false)]
    [InlineData("\u202EtaP", false)]
    [InlineData("Pat \uD83D", false)]
    public void ASignersName_HasLettersOfAnyScript_AndNoSymbols(string name, bool valid)
        => Assert.Equal(valid, SignerNames.IsValid(name));

    [Theory]
    [InlineData("\u200EPat Doe\u200F", "Pat Doe")]
    [InlineData("Pat\u200B \uFEFFDoe", "Pat Doe")]
    [InlineData("Pat Do\u00ADe", "Pat Doe")]
    [InlineData("\u202APat  Doe\u202C", "Pat Doe")]
    [InlineData("Pat\u200D Doe\u200C", "Pat Doe")]
    [InlineData("\u0639\u0644\u06CC\u200C\u0631\u0636\u0627", "\u0639\u0644\u06CC\u200C\u0631\u0636\u0627")]
    [InlineData("\u0915\u094D\u200D\u0937", "\u0915\u094D\u200D\u0937")]
    [InlineData("\u200E\u200B", null)]
    public void ASignersName_LosesTheInvisibleCharactersItWasPastedWith(string name, string expected)
    {
        // Act
        var cleaned = SignerNames.Clean(name);

        // Assert
        Assert.Equal(expected, cleaned);
        Assert.True(SignerNames.IsValid(cleaned));
    }

    [Theory]
    [InlineData("member1", "home@example.com", "work@example.com", false)]
    [InlineData("member1", null, "work@example.com", false)]
    [InlineData("member2", null, "other@example.com", true)]
    [InlineData("member2", "home@example.com", "home@example.com", true)]
    public void AMembersOwnWaiver_IsForThatMember_WhateverAddressItWentTo(string visitorUserId, string sentTo, string visitorEmail, bool wrong)
    {
        // Arrange: the request names the member as its party.
        var request = new SignatureRequest
        {
            Signer = new SignatureSigner { Name = "Ann Doe", Party = new PartyRef(PartyKinds.User, "member1"), Email = sentTo },
        };
        var visitor = new SignatureSubmission { UserId = visitorUserId, UserEmail = visitorEmail };

        // Act
        var isWrong = DefaultSignatureRequestService.IsWrongPerson(request, visitor);

        // Assert
        Assert.Equal(wrong, isWrong);
        Assert.Equal(!wrong, DefaultSignatureRequestService.IsSigner(request, visitor));
    }

    [Fact]
    public async Task TheCertificate_NamesTheSignerAndTheWayTheySigned_UnderTwoLabels()
    {
        // Arrange
        await using var services = new ServiceCollection().BuildServiceProvider();

        // Act
        var document = await CreateCertificates(services).BuildAsync(CreateSigned("I agree."), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("Signed by", document.RecipientTitle);
        Assert.DoesNotContain(document.Fields, field => field.Label == document.RecipientTitle);
        Assert.Equal("Typing their name", Assert.Single(document.Fields, field => field.Label == "How").Value);
    }

    [Theory]
    [InlineData("Sign it \U0001F600")]
    [InlineData("\u05E9\u05DC\u05D5\u05DD")]
    public async Task ANoteThePdfCantShow_NeverKeepsTheCopyFromBeingMade(string note)
    {
        // Arrange
        var written = new List<BusinessDocument>();
        await using var services = CreateAsciiServices(written);
        var request = CreateSigned("I agree.");
        request.Message = note;

        // Act
        var stored = await CreateCertificates(services).StoreAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("copy1", stored);
        Assert.True(request.HasSignedCopy());
        var sections = written[^1].Sections;
        Assert.Equal("I agree.", sections[0].Text);
        Assert.Contains("kept with the signature request", Assert.Single(sections, section => section.Title.StartsWith("Note from the sender", StringComparison.Ordinal)).Text, StringComparison.Ordinal);
        Assert.Contains("Contoso", written[^1].Footer, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatIsNotSigned_IsLeftOut_WhenThePdfCantShowIt_AndTheCertificateSaysSo()
    {
        // Arrange: a site name, a browser and a module's additions with characters the PDF can't show.
        var written = new List<BusinessDocument>();
        var contributor = new Mock<ISignatureCertificateContributor>();
        contributor.Setup(value => value.ContributeAsync(It.IsAny<SignatureCertificateContext>(), It.IsAny<CancellationToken>()))
            .Callback((SignatureCertificateContext context, CancellationToken _) =>
            {
                context.Document.Sections.Add(new BusinessDocumentSection("Account", "\U0001F3E6"));
                context.Document.Sections.Add(new BusinessDocumentSection("Amount", "$20"));
                context.Document.Fields.Add(new BusinessDocumentField("Mood", "\U0001F600"));
                context.Document.Watermark = "\u2605";
            })
            .Returns(Task.CompletedTask);
        await using var services = CreateAsciiServices(written, collection => collection.AddSingleton(contributor.Object));
        var request = CreateSigned("I agree.");
        request.Evidence.UserAgent = "Browser \u00E9";

        // Act
        var stored = await CreateCertificates(services, "Contoso \U0001F680").StoreAsync(request, TestContext.Current.CancellationToken);

        // Assert
        var document = written[^1];
        Assert.Equal("copy1", stored);
        Assert.Equal("$20", Assert.Single(document.Sections, section => section.Title == "Amount").Text);
        Assert.Contains("can't show", Assert.Single(document.Sections, section => section.Title == "Account").Text, StringComparison.Ordinal);
        Assert.DoesNotContain(document.Fields, field => field.Label == "Mood");
        Assert.Null(document.Watermark);
        var certificate = Assert.Single(document.Sections, section => section.Title == "Certificate of signature").Text;
        Assert.Contains("Left out:", certificate, StringComparison.Ordinal);
        Assert.Contains("Browser \\u00E9", certificate, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("text")]
    [InlineData("name")]
    [InlineData("consent")]
    public async Task WhatWasSigned_ANameAndEvidence_AreNeverLeftOut(string place)
    {
        // Arrange: a note stands in the way too, and isn't named as the reason.
        await using var services = CreateAsciiServices([]);
        var request = CreateSigned(place == "text" ? "Pay \u00A35." : "I agree.");
        request.Message = "\U0001F600";

        if (place == "name")
        {
            request.Evidence.SignerName = "Pat \u00A3";
        }

        if (place == "consent")
        {
            request.Evidence.ConsentText = "I agree to \u00A35.";
        }

        // Act
        var stored = await CreateCertificates(services).StoreAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(stored);
        Assert.Equal((BusinessDocumentPdfProblem.MissingCharacters, "\u00A3"), (request.CertificateProblem, request.CertificateMissingCharacters));
    }

    [Theory]
    [InlineData("en-US", "Tuesday, December 1, 2026")]
    [InlineData("de-DE", "Dienstag, 1. Dezember 2026")]
    public async Task TheCertificate_IsWrittenInTheSitesCulture_WhoeverSigns(string siteCulture, string date)
    {
        // Arrange: the signer reads the site in Japanese.
        var localization = Mock.Of<ILocalizationService>(service => service.GetDefaultCultureAsync() == Task.FromResult(siteCulture));
        await using var services = new ServiceCollection().AddSingleton(localization).BuildServiceProvider();
        var request = CreateSigned("I agree.");
        request.Evidence.SignedUtc = new DateTime(2026, 12, 1, 17, 0, 0, DateTimeKind.Utc);
        BusinessDocument document;

        // Act
        using (CultureScope.Create("ja-JP"))
        {
            document = await CreateCertificates(services).BuildAsync(request, TestContext.Current.CancellationToken);

            Assert.Equal("ja-JP", CultureInfo.CurrentUICulture.Name);
        }

        // Assert
        Assert.Equal(siteCulture, document.Culture);
        Assert.Contains(document.Fields, field => field.Value?.StartsWith(date, StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task TheCertificate_HasEnglishLabels_WhenThePdfCantShowTheOnesOfTheSitesCulture()
    {
        // Arrange: a French date in December has an accent.
        var written = new List<BusinessDocument>();
        var localization = Mock.Of<ILocalizationService>(service => service.GetDefaultCultureAsync() == Task.FromResult("fr-FR"));
        await using var services = CreateAsciiServices(written, collection => collection.AddSingleton(localization));
        var request = CreateSigned("I agree.");
        request.Evidence.SignedUtc = new DateTime(2026, 12, 1, 17, 0, 0, DateTimeKind.Utc);
        request.Message = "By Friday.";

        // Act
        var stored = await CreateCertificates(services).StoreAsync(request, TestContext.Current.CancellationToken);

        // Assert: nothing that can be shown is lost.
        Assert.Equal("copy1", stored);
        Assert.Equal("en", written[^1].Culture);
        Assert.Contains(written[^1].Sections, section => section.Text == "By Friday.");
    }

    [Theory]
    [InlineData(BusinessDocumentPdfProblem.MissingCharacters, false)]
    [InlineData(BusinessDocumentPdfProblem.None, true)]
    public async Task ALinkHolderWhoAsksForTheCopy_NeverHasOneMade_ThatCantBe(BusinessDocumentPdfProblem problem, bool served)
    {
        // Arrange
        var request = CreateSigned("Pay \u00A35.");
        request.CertificateProblem = problem;
        var requests = Mock.Of<ISignatureRequestService>(service => service.OpenAsync(It.IsAny<string>(), It.IsAny<SignatureSubmission>(), It.IsAny<CancellationToken>()) == Task.FromResult(new SignatureLink { State = SignatureLinkState.Signed, Request = request }));
        var certificates = new Mock<ISignatureCertificateService>();
        certificates.Setup(service => service.GetAsync(request, It.IsAny<CancellationToken>())).ReturnsAsync(new SignatureCertificate("signed.pdf", [1]));
        await using var services = new ServiceCollection().AddSingleton(certificates.Object).BuildServiceProvider();
        using var controller = CreateSignController(requests, services);

        // Act
        var result = await controller.SignedCopy("link1");

        // Assert
        Assert.Equal(served, result is FileContentResult);
        certificates.Verify(service => service.GetAsync(request, It.IsAny<CancellationToken>()), served ? Times.Once() : Times.Never());
    }

    [Fact]
    public async Task ReadingTheCertificate_ReturnsNothing_WhenItCantBeMade()
    {
        // Arrange
        var renderer = new Mock<IBusinessDocumentPdfRenderer>();
        renderer.Setup(value => value.RenderExactAsync(It.IsAny<BusinessDocument>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("The renderer failed on purpose."));
        await using var services = new ServiceCollection().AddSingleton(renderer.Object).BuildServiceProvider();

        // Act
        var read = await CreateCertificates(services).GetAsync(CreateSigned("I agree."), TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(read);
    }

    [Fact]
    public async Task TheCertificate_PrintsTheSendersNoteApart_AndThatAnotherAccountWasSignedIn()
    {
        // Arrange
        await using var services = new ServiceCollection().BuildServiceProvider();
        var request = CreateSigned("I agree.");
        request.Message = "Please sign by Friday.";
        request.Evidence.ConsentText = "I sign electronically.";
        request.Evidence.OtherSignedInUserId = "clerk1";

        // Act
        var document = await CreateCertificates(services).BuildAsync(request, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(
            ["Agreement", "Consent to sign electronically", "Note from the sender (not part of the document signed)", "Certificate of signature"],
            document.Sections.Select(section => section.Title));
        Assert.Equal(("I agree.", "Please sign by Friday."), (document.Sections[0].Text, document.Sections[2].Text));
        Assert.Contains("Another account was signed in", document.Sections[3].Text, StringComparison.Ordinal);
        Assert.DoesNotContain("clerk1", document.Sections[3].Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AssentMethod.Drawn, true)]
    [InlineData(AssentMethod.Typed, false)]
    public async Task TheCertificate_ShowsADrawnSignature(AssentMethod method, bool shown)
    {
        // Arrange
        var drawing = SignaturePng.Create();
        await using var services = new ServiceCollection().BuildServiceProvider();
        var certificates = CreateCertificates(services);
        var request = new SignatureRequest
        {
            ItemId = "request1",
            DocumentTitle = "Agreement",
            DocumentText = "I agree.",
            Signer = new SignatureSigner { Name = "Pat Doe" },
            Evidence = new AssentEvidence
            {
                Method = method,
                SignerName = "Pat Doe",
                TypedName = method == AssentMethod.Typed ? "Pat Doe" : null,
                DrawnImage = method == AssentMethod.Drawn ? SignaturePng.ToDataUrl(drawing) : null,
                SignedUtc = _now,
            },
        };

        // Act
        var document = await certificates.BuildAsync(request, TestContext.Current.CancellationToken);

        // Assert: between the document and the certificate, with no heading for a consent text nobody was shown.
        Assert.Equal(
            shown ? ["Agreement", "Signature of Pat Doe", "Certificate of signature"] : ["Agreement", "Certificate of signature"],
            document.Sections.Select(section => section.Title));
        Assert.Equal(shown ? drawing : null, document.Sections[1].Image);
    }

    private static SignatureRequest CreateSigned(string text)
        => new()
        {
            ItemId = "request1",
            Status = SignatureRequestStatus.Signed,
            DocumentTitle = "Agreement",
            DocumentText = text,
            DocumentSha256 = AssentHashing.Sha256(text),
            Signer = new SignatureSigner { Name = "Pat Doe" },
            Evidence = new AssentEvidence
            {
                Method = AssentMethod.Typed,
                SignerName = "Pat Doe",
                TypedName = "Pat Doe",
                DocumentSha256 = AssentHashing.Sha256(text),
                SignedUtc = _now,
            },
        };

    private static Mock<IAttachmentService> CreateAttachments()
    {
        var attachments = new Mock<IAttachmentService>();
        attachments.Setup(service => service.AddAsync(It.IsAny<IReadOnlyList<AttachmentUpload>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttachmentResult { Attachments = [new Attachment { ItemId = "copy1" }] });

        return attachments;
    }

    private static SignController CreateSignController(ISignatureRequestService requests, IServiceProvider services)
        => new(requests, tokens: null, clientIPAddressAccessor: null)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = services } },
        };

    // A server without a TrueType font, whose PDFs have ASCII only.
    private static ServiceProvider CreateAsciiServices(List<BusinessDocument> written, Action<IServiceCollection> configure = null)
    {
        var pdf = new BusinessDocumentPdfRenderer(new NullBusinessDocumentLogoLoader(), new PassThroughStringLocalizer<BusinessDocumentPdfRenderer>(), NullLogger<BusinessDocumentPdfRenderer>.Instance)
        {
            Fonts = new CrestApps.OrchardCore.Pdf.PdfFontSet(null, null),
            FindFonts = _ => null,
        };
        var renderer = new Mock<IBusinessDocumentPdfRenderer>();
        renderer.Setup(value => value.CanWrite(It.IsAny<string>())).Returns((string text) => pdf.CanWrite(text));
        renderer.Setup(value => value.RenderExactAsync(It.IsAny<BusinessDocument>(), It.IsAny<CancellationToken>()))
            .Returns((BusinessDocument document, CancellationToken cancellationToken) =>
            {
                written.Add(document);

                return pdf.RenderExactAsync(document, cancellationToken);
            });

        var services = new ServiceCollection()
            .AddSingleton(renderer.Object)
            .AddSingleton(CreateAttachments().Object);
        configure?.Invoke(services);

        return services.BuildServiceProvider();
    }

    private static DefaultSignatureCertificateService CreateCertificates(IServiceProvider services, string siteName = "Contoso")
    {
        var settings = Mock.Of<ISite>(site => site.SiteName == siteName);
        var siteService = Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult(settings));
        var localClock = new Mock<ILocalClock>();
        localClock.Setup(value => value.GetLocalTimeZoneAsync()).ReturnsAsync(Mock.Of<ITimeZone>(zone => zone.TimeZoneId == "UTC"));
        localClock.Setup(value => value.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).ReturnsAsync((DateTimeOffset utc) => utc);

        return new DefaultSignatureCertificateService(
            CreateFactory(new SignatureSettings()),
            siteService,
            localClock.Object,
            services,
            NullLogger<DefaultSignatureCertificateService>.Instance,
            new CrestApps.OrchardCore.Tests.Telephony.Doubles.PassThroughStringLocalizer<DefaultSignatureCertificateService>());
    }

    // Indents and numbers use a no-break space, which the PDF keeps where a line wraps.
    private static string ToText(string html)
        => CertificateText.FromHtml(html, new PassThroughStringLocalizer<SignaturesEvidenceTests>()).Replace('\u00A0', ' ').Replace(". \n", ".\n", StringComparison.Ordinal);

    private static DefaultAssentEvidenceFactory CreateFactory(SignatureSettings settings)
    {
        var site = new Mock<ISite>();
        site.Setup(value => value.GetOrCreate<SignatureSettings>()).Returns(settings);

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(site.Object);

        var clock = new Mock<IClock>();
        clock.SetupGet(value => value.UtcNow).Returns(DateTime.SpecifyKind(_now, DateTimeKind.Unspecified));

        return new DefaultAssentEvidenceFactory(
            new EvidenceAddresses(ConsentAddressesDoubles.Protector()),
            siteService.Object,
            clock.Object,
            new PassThroughStringLocalizer<DefaultAssentEvidenceFactory>());
    }
}
