using System.Text;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;

namespace Notes.API.Tests;

public class TotpTests
{
    private static readonly byte[] RfcSecret = "12345678901234567890"u8.ToArray();

    // RFC 6238, appendix B (the last 6 of its 8 digits)
    [Theory]
    [InlineData(59, "287082")]
    [InlineData(1111111109, "081804")]
    [InlineData(1111111111, "050471")]
    [InlineData(1234567890, "005924")]
    [InlineData(2000000000, "279037")]
    [InlineData(20000000000, "353130")]
    public void GetCode_MatchesTheRfc(long seconds, string code)
        => Assert.Equal(code, Totp.GetCode(RfcSecret, Totp.GetStep(DateTimeOffset.FromUnixTimeSeconds(seconds))));

    [Theory]
    [InlineData(-2, false)]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    [InlineData(2, false)]
    public void FindStep_AcceptsOneStepOfDrift(int steps, bool isValid)
    {
        var time = DateTimeOffset.FromUnixTimeSeconds(1234567890);
        var step = Totp.GetStep(time) + steps;

        Assert.Equal(isValid
                         ? step
                         : null,
                     Totp.FindStep(RfcSecret, Totp.GetCode(RfcSecret, step), time));
    }

    // RFC 4648, 10, without the padding
    [Theory]
    [InlineData("", "")]
    [InlineData("f", "MY")]
    [InlineData("fo", "MZXQ")]
    [InlineData("foo", "MZXW6")]
    [InlineData("foob", "MZXW6YQ")]
    [InlineData("fooba", "MZXW6YTB")]
    [InlineData("foobar", "MZXW6YTBOI")]
    public void Base32_MatchesTheRfc(string text, string encoded)
    {
        Assert.Equal(encoded, Base32.Encode(Encoding.ASCII.GetBytes(text)));
        Assert.Equal(text, Encoding.ASCII.GetString(TwoFactorExtensions.FromBase32(encoded)));
    }

    [Fact]
    public void GetUri_EscapesTheNames()
        => Assert.Equal("otpauth://totp/Notes:J%C3%B3zsi%20%26%20co%3F?secret=ABCD&issuer=Notes", Totp.GetUri("Notes", "Józsi & co?", "ABCD"));
}