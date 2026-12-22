using System.Net;
using Notes.API.Tests.Infrastructure;

namespace Notes.API.Tests;

public class SecurityHeaderTests
{
    [Theory]
    [InlineData("/")]
    [InlineData("/settings/account")]
    [InlineData("/api/Info")]
    [InlineData("/api/NoSuchThing")]
    public async Task Responses_AllowOnlyTheAppsOwnScripts(string path)
    {
        await using var factory = new NotesApiFactory();

        var policy = GetPolicy(await factory.CreateApiClient().Get(path));

        Assert.Contains("default-src 'self';", policy);
        Assert.Contains("script-src 'self';", policy);
        Assert.Contains("frame-ancestors 'none'", policy);
    }

    [Fact]
    public async Task ScalarPage_MayRunItsInlineScripts()
    {
        await using var factory = new NotesApiFactory();

        var response = await factory.CreateApiClient().Get("/scalar/v1");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("frame-ancestors 'none'", GetPolicy(response));
    }

    private static string GetPolicy(HttpResponseMessage response)
        => Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
}
