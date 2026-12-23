using Notes.Droid;

namespace Notes.API.Tests.Droid;

/// <summary>
///     The sharing links that the Android app opens (linked from Notes.Droid, which a net11.0 project can't reference).
/// </summary>
public class ShareLinkTests
{
    private const string Token = "AbCdEfGhIjKlMnOpQrStUvWxYz0123456789-_AbCdE";

    [Theory]
    [InlineData("https://notes.example/share#" + Token, "https://notes.example")]
    [InlineData("HTTPS://Notes.Example:443/share#" + Token, "https://notes.example")]
    [InlineData("https://notes.example:8443/share#" + Token, "https://notes.example:8443")]
    [InlineData("http://localhost:9853/share#" + Token, "http://localhost:9853")]
    public void Parse_SharingLink_IsTaken(string address, string server)
    {
        var link = ShareLink.Parse(address);

        Assert.Equal(new(server, Token), link);
        Assert.Equal($"/share#{Token}", link!.Path);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("/share#" + Token)]
    [InlineData("notes.example/share#" + Token)]
    [InlineData("javascript:alert(1)//share#" + Token)]
    [InlineData("file:///share#" + Token)]
    [InlineData("ftp://notes.example/share#" + Token)]
    [InlineData("https://notes.example@evil.example/share#" + Token)]
    [InlineData("https://notes.example/#" + Token)]
    [InlineData("https://notes.example/public#" + Token)]
    [InlineData("https://notes.example/share/#" + Token)]
    [InlineData("https://notes.example/SHARE#" + Token)]
    [InlineData("https://notes.example/a/share#" + Token)]
    [InlineData("https://notes.example/share?note=new#" + Token)]
    [InlineData("https://notes.example/share?" + Token)]
    [InlineData("https://notes.example/share")]
    [InlineData("https://notes.example/share#")]
    [InlineData("https://notes.example/share#" + Token + "a")]
    [InlineData("https://notes.example/share#a" + Token)]
    [InlineData("https://notes.example/share#AbCdEfGhIjKlMnOpQrStUvWxYz0123456789-_AbCd")]
    [InlineData("https://notes.example/share#AbCdEfGhIjKlMnOpQrStUvWxYz0123456789-_AbC'")]
    [InlineData("https://notes.example/share#AbCdEfGhIjKlMnOpQrStUvWxYz0123456789-_AbCé")]
    public void Parse_AnythingElse_IsRefused(string? address)
        => Assert.Null(ShareLink.Parse(address));

    [Theory]
    [InlineData("https://notes.example.evil.example/share#")]
    [InlineData("http://notes.example/share#")]
    [InlineData("https://notes.example:444/share#")]
    public void Parse_AnotherServer_IsNotTheSame(string address)
        => Assert.NotEqual("https://notes.example", ShareLink.Parse(address + Token)?.Server);
}