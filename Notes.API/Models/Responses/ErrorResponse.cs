namespace Notes.API.Models.Responses;

/// <summary>
///     The body of every error response. The client localizes <see cref="Code" />.
/// </summary>
public class ErrorResponse
{
    public required string Code { get; set; }

    public string? Message { get; set; }
}