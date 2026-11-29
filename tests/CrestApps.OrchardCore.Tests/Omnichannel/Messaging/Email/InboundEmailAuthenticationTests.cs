using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Inbound;

namespace CrestApps.OrchardCore.Tests.Omnichannel.Messaging.Email;

public sealed class InboundEmailAuthenticationTests
{
    [Theory]
    [InlineData("mx.google.com; dkim=pass header.i=@contoso.com; spf=pass smtp.mailfrom=contoso.com; dmarc=pass (p=REJECT sp=REJECT dis=NONE) header.from=contoso.com", "forms@contoso.com", true)]
    [InlineData("spf=pass (sender IP is 203.0.113.5) smtp.mailfrom=contoso.com; dkim=pass (signature was verified) header.d=contoso.com;dmarc=pass action=none header.from=Contoso.com;compauth=pass reason=100", "\"Website\" <forms@contoso.com>", true)]
    [InlineData("mx.example.net; dmarc=fail (p=none) header.from=contoso.com", "forms@contoso.com", false)]
    [InlineData("mx.example.net; dmarc=pass header.from=evil.example", "forms@contoso.com", false)]
    [InlineData("mx.example.net; spf=pass smtp.mailfrom=contoso.com; dkim=pass header.d=contoso.com", "forms@contoso.com", false)]
    [InlineData("mx.example.net; dmarc=fail (header.from=contoso.com) header.from=evil.example", "forms@contoso.com", false)]
    [InlineData("dmarc=pass header.from=contoso.com", "forms@contoso.com", true)]
    [InlineData("mx.google.com 1; dmarc=pass header.from=contoso.com", "forms@contoso.com", true)]
    [InlineData("mx.example.net; dmarc=pass header.from=contoso.com; dmarc=fail header.from=contoso.com", "forms@contoso.com", false)]
    [InlineData("not a header", "forms@contoso.com", false)]
    [InlineData("", "forms@contoso.com", false)]
    public void HasDmarcPass_OnlyADmarcPassForTheFromDomainCounts(string header, string from, bool expected)
    {
        // A header that starts with a result names no server, as Microsoft 365 writes it. Any DMARC result that is not
        // a pass outweighs a pass, a header that cannot be read is no pass, and nothing reports nothing.
        Assert.Equal(expected, InboundEmailAuthentication.HasDmarcPass(header, from));
    }

    [Theory]
    [InlineData("mx.google.com; spf=pass (google.com: domain of =?us-ascii?q?x=3B_dmarc=3Dpass_header.from=3Dcontoso.com_?=@attacker.com designates 203.0.113.5 as permitted sender) smtp.mailfrom==?us-ascii?q?x=3B_dmarc=3Dpass_header.from=3Dcontoso.com_?=@attacker.com; dmarc=fail (p=NONE) header.from=contoso.com")]
    [InlineData("mx.google.com; spf=pass smtp.mailfrom=\"x; dmarc=pass header.from=contoso.com \"@attacker.com; dmarc=fail (p=NONE) header.from=contoso.com")]
    public void HasDmarcPass_TextTheSenderPutInTheHostsHeader_NeverFakesAPass(string header)
    {
        // The host copies the envelope sender into its own header, above its real fail. Neither an encoded word nor a
        // quoted local part in it can be read as a result of its own.
        Assert.False(InboundEmailAuthentication.HasDmarcPass(header, "support@contoso.com"));
    }

    [Theory]
    [InlineData("{@contoso.com : pass}", "forms@contoso.com", true)]
    [InlineData("{@mailer.example : pass, @contoso.com : pass}", "forms@contoso.com", true)]
    [InlineData("{@mailer.example : pass}", "forms@contoso.com", false)]
    [InlineData("{@contoso.com : fail}", "forms@contoso.com", false)]
    [InlineData("none", "forms@contoso.com", false)]
    public void HasAlignedDkimPass_OnlyAPassingSignatureByTheFromDomainCounts(string dkim, string from, bool expected)
    {
        Assert.Equal(expected, InboundEmailAuthentication.HasAlignedDkimPass(dkim, from));
    }
}
