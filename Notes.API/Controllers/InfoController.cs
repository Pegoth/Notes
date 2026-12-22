using System.Net.Mime;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Notes.API.Models.Configs;
using Notes.API.Models.Responses.Info;
using Notes.API.Utils;

namespace Notes.API.Controllers;

[ApiController]
[Route("api/[controller]")]
public class InfoController(PasskeysConfig passkeys) : ControllerBase
{
    private static readonly string Version = typeof(InfoController).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    /// <summary>
    ///     Returns the server version, the supported client protocol versions, and whether users can log in with passkeys.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<InfoResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    public Task<IActionResult> Get(CancellationToken cancellationToken = default)
        => Task.FromResult<IActionResult>(Ok(new InfoResponse
        {
            Version            = Version,
            ProtocolVersion    = ClientProtocol.Current,
            MinProtocolVersion = ClientProtocol.Minimum,
            Passkeys           = passkeys.Enabled
        }));
}