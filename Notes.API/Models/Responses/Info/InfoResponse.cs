namespace Notes.API.Models.Responses.Info;

public class InfoResponse
{
    public required string Version { get; set; }

    public required int ProtocolVersion { get; set; }

    public required int MinProtocolVersion { get; set; }
}