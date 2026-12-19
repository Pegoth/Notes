namespace Notes.API.Models.Responses.Connections;

public class ConnectionApproveResponse
{
    /// <summary>
    ///     Goes back to the authorization endpoint as the <c>ticket</c> parameter. Works once, for a few minutes.
    /// </summary>
    public required string Ticket { get; set; }
}
