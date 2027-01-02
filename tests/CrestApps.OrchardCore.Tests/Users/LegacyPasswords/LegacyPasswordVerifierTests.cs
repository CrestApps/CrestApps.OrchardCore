using CrestApps.OrchardCore.Users.Core.LegacyPasswords;

namespace CrestApps.OrchardCore.Tests.Users.LegacyPasswords;

/// <summary>
/// The hashes are the published test vectors of SHA-512 crypt, and hashes PHP 8 made for the passwords it is asked for.
/// </summary>
public sealed class LegacyPasswordVerifierTests
{
    private const string Unicode = "Grüße-пароль-密码-🔑";

    public static TheoryData<string, string> Sha512Hashes => new()
    {
        { "Hello world!", "$6$saltstring$svn8UoSVapNtMuq1ukKS4tPQd8iKwSMHWjl/O817G3uBnIFNjnQJuesI68u4OTLiBFdcbYEdFCoEOfaS35inz1" },
        { "Hello world!", "$6$rounds=10000$saltstringsaltst$OW1/O6BYHV6BcXZu8QVeXbDWra3Oeqh0sbHbbMCVNSnCM/UrjmM0Dp8vOuZeHBy/YTBmSK6H9qs/y3RnOaw5v." },
        { "This is just a test", "$6$rounds=5000$toolongsaltstrin$lQ8jolhgVRVhY4b5pZKaysCLi0QBxGoNeKQzQ3glMhwllF7oGDZxUhx1yxdYcz/e1JSbq3y6JMxxl8audkUEm0" },
        { "a very much longer text to encrypt.  This one even stretches over morethan one line.", "$6$rounds=1400$anotherlongsalts$POfYwTEok97VWcjxIiSOjiykti.o/pQs.wPvMxQ6Fm7I6IoYN3CmLs66x9t0oSwbtEW7o7UmJEiDwGqd8p4ur1" },
        { "we have a short salt string but not a short password", "$6$rounds=77777$short$WuQyW2YR.hBNpjjRhpYD/ifIw05xdfeEyQoMxIXbkvr0gge1a1x3yRULJ5CCaUeOxFmtlcGZelFl5CxtgfiAc0" },
        { "a short string", "$6$rounds=123456$asaltof16chars..$BtCwjqMJGx5hrJhZywWvt0RLE8uZ4oPwcelCjmw2kSYu.Ec6ycULevoBK25fs2xXgMNrCzIMVcgEJAstJeonj1" },
        { "the minimum number is still observed", "$6$rounds=1000$roundstoolow$kUMsbe306n21p9R.FRkW3IGn.S9NPN0x50YhH1xhLsPuWGsUSklZt58jaTfF4ZEQpyUNGc0dqbpBYYBaHHrsX." },
        { Unicode, "$6$rounds=5000$abcdefghijklmnop$qKVLPHI.aPT10NyBuVHfu4n8y0oNXuLF2jSLXkZtoNB8UxsCav7gkeEhm83FeksN/lgP8hco8viN.nuUP2VDt/" },
        { "", "$6$rounds=5000$abcdefghijklmnop$6.vC8ffobuN7AxcHvesxeeksF2DXFfpYyFt3PFU8pYpEQPhWFSN7hwaUQRfHg/LkfB3jIPEitUcU7ZTqjaQUp1" },
        { new string('x', 64), "$6$rounds=5000$abcdefgh$J74PEApZRYnxFxfV7YR9J1SNDZA/y9/0zjoD/.pAGZufEnXskYcAOuzejxsvcHUUKaiVU43hXJUUM0/I8NBis1" },
        { new string('y', 128) + "pepper-Pepper", "$6$rounds=5000$abcdefgh$CcV8dK/wqhXIWRJScgbWaEqYxXRzzFiQGDnarrWBaPaaJ7h/p6tU/XqGTs6wkORGJAeTEIJlyoqHyxSjSD5gj0" },
    };

    // bcrypt reads 72 bytes, so the two long passwords are cut, one of them in the middle of its characters.
    public static TheoryData<string, string> BcryptHashes => new()
    {
        { "Hello world!", "$2y$10$abcdefghijklmnopqrstuu0uIewG7hXDJNtk3ib048WCtX.0JsFiS" },
        { Unicode, "$2y$10$abcdefghijklmnopqrstuu3Igh2WowwSySIKfMfJBJatNvQp9vgti" },
        { new string('z', 80), "$2y$10$abcdefghijklmnopqrstuubOnlcRXxFKdPW7F1Y8v8IF.4Z8A7h16" },
        { new string('ü', 40), "$2y$10$abcdefghijklmnopqrstuue/rRniplgs525YMIiQV4eFopDb.i1Hq" },
        { "a", "$2a$10$abcdefghijklmnopqrstuuj/LkVFwQAC6H0GkC0f1Bcmj82rKvDn." },
    };

    [Theory]
    [MemberData(nameof(Sha512Hashes))]
    public void Sha512Crypt_OfAnotherSystem_IsVerified(string password, string hash)
    {
        var verifier = new Sha512CryptPasswordVerifier();

        Assert.True(verifier.CanVerify(hash));
        Assert.True(verifier.Verify(hash, password));
        Assert.False(verifier.Verify(hash, password + "x"));
        Assert.False(new BcryptPasswordVerifier().CanVerify(hash));
    }

    [Theory]
    [MemberData(nameof(BcryptHashes))]
    public void Bcrypt_OfAnotherSystem_IsVerified(string password, string hash)
    {
        var verifier = new BcryptPasswordVerifier();

        Assert.True(verifier.CanVerify(hash));
        Assert.True(verifier.Verify(hash, password));
        Assert.False(verifier.Verify(hash, "x" + password));
        Assert.False(new Sha512CryptPasswordVerifier().CanVerify(hash));
    }

    // The last ones ask for more work than a sign-in may cost: a file of another system could stop the site with them.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not cached")]
    [InlineData("5f4dcc3b5aa765d61d8327deb882cf99")]
    [InlineData("$1$abcdefgh$irWbblnpmw.5z7wgBnprh0")]
    [InlineData("$2y$10$abcdefghijklmnopqrstuu0uIewG7hXDJNtk3ib048WCtX.0JsFi")]
    [InlineData("$2y$10$abcdefghijklmnopqrstuu0uIewG7hXDJNtk3ib048WCtX.0JsFiS\n")]
    [InlineData("$2y$31$abcdefghijklmnopqrstuu0uIewG7hXDJNtk3ib048WCtX.0JsFiS")]
    [InlineData("$6$rounds=999999999$saltstring$svn8UoSVapNtMuq1ukKS4tPQd8iKwSMHWjl/O817G3uBnIFNjnQJuesI68u4OTLiBFdcbYEdFCoEOfaS35inz1")]
    public void AHash_ThatIsNotKnownOrCostsTooMuch_IsRefused(string hash)
    {
        Assert.False(new Sha512CryptPasswordVerifier().CanVerify(hash));
        Assert.False(new Sha512CryptPasswordVerifier().Verify(hash, "Hello world!"));
        Assert.False(new BcryptPasswordVerifier().CanVerify(hash));
        Assert.False(new BcryptPasswordVerifier().Verify(hash, "Hello world!"));
    }
}
