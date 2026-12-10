using System.Net;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;

namespace Notes.API.Tests;

public class ClientHeaderTests
{
    [Fact]
    public async Task DeviceTokenRequest_IsExempt()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient(clientHeader: false);
        client.DefaultRequestHeaders.Add("Authorization", "Device not-a-token");

        // Gets past the header check, then fails authentication
        var response = await client.PostJson("/api/Auth/Logout");

        await response.AssertError(HttpStatusCode.Unauthorized, ErrorCodes.Unauthorized);
    }

    [Fact]
    public async Task Get_WithoutHeader_IsAllowed()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient(clientHeader: false);

        var response = await client.Get("/api/Info");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task OutdatedVersion_Returns426ClientOutdated()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient(clientHeader: false);
        client.DefaultRequestHeaders.Add(ClientProtocol.HeaderName, (ClientProtocol.Minimum - 1).ToString());

        await (await client.Get("/api/Info")).AssertError(HttpStatusCode.UpgradeRequired, ErrorCodes.ClientOutdated);
        await (await client.LoginRaw(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword)).AssertError(HttpStatusCode.UpgradeRequired, ErrorCodes.ClientOutdated);
    }

    [Fact]
    public async Task Post_WithNonNumericHeader_Returns400MissingClientHeader()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient(clientHeader: false);
        client.DefaultRequestHeaders.Add(ClientProtocol.HeaderName, "abc");

        var response = await client.LoginRaw(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword);

        await response.AssertError(HttpStatusCode.BadRequest, ErrorCodes.MissingClientHeader);
    }

    [Fact]
    public async Task Post_WithoutHeader_Returns400MissingClientHeader()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient(clientHeader: false);

        // Login too, so a cross-site form can't log the victim into another account
        var response = await client.LoginRaw(NotesApiFactory.AdminUserName, NotesApiFactory.AdminPassword);

        await response.AssertError(HttpStatusCode.BadRequest, ErrorCodes.MissingClientHeader);
        Assert.Null(response.GetSessionCookie());
    }
}