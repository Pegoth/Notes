using System.Net;
using System.Net.Mime;
using System.Text;
using Notes.API.Tests.Infrastructure;
using Notes.API.Utils;

namespace Notes.API.Tests;

public class ErrorBodyTests
{
    [Fact]
    public async Task MissingFileOutsideTheApi_HasNoBody()
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();

        var response = await client.Get("/missing.png");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Null(response.Content.Headers.ContentType);
    }

    // Answered by ASP.NET itself (no endpoint, wrong method, wrong content type), not by a controller
    [Theory]
    [InlineData("GET", "/api/Nope", null, HttpStatusCode.NotFound, ErrorCodes.NotFound)]
    [InlineData("PUT", "/api/Info", MediaTypeNames.Application.Json, HttpStatusCode.MethodNotAllowed, ErrorCodes.InvalidRequest)]
    [InlineData("POST", "/api/Auth/Login", MediaTypeNames.Text.Plain, HttpStatusCode.UnsupportedMediaType, ErrorCodes.InvalidRequest)]
    public async Task UnmatchedApiRequest_ReturnsAnErrorResponse(string method, string path, string? contentType, HttpStatusCode status, string code)
    {
        await using var factory = new NotesApiFactory();
        var             client  = factory.CreateApiClient();
        var             request = new HttpRequestMessage(new(method), path);
        if (contentType is not null)
            request.Content = new StringContent("{}", Encoding.UTF8, contentType);

        var response = await client.SendAsync(request, TestContext.Current.CancellationToken);

        await response.AssertError(status, code);
    }
}
