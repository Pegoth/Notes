using System.Net.Mime;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;
using Notes.API.Authentication;
using Notes.API.Models.Responses;
using Notes.API.Models.Responses.Widget;
using Notes.API.Models.Responses.Widget.Sub;
using Notes.API.Utils;
using Notes.Persistence;
using Notes.Persistence.Models;

namespace Notes.API.Controllers;

/// <summary>
///     The read-only feed of the Android widgets. Accepts only device sessions (<c>Authorization: Device &lt;token&gt;</c>).
///     Not a <see cref="Base.ControllerWithUserBase" />: its <c>[Authorize]</c> would add the cookie session policy.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = SessionPolicies.Device)]
[ProducesResponseType<ErrorResponse>(StatusCodes.Status401Unauthorized, MediaTypeNames.Application.Json)]
[ProducesResponseType<ErrorResponse>(StatusCodes.Status429TooManyRequests, MediaTypeNames.Application.Json)]
public class WidgetController(NotesDbContext db) : ControllerBase
{
    /// <summary>
    ///     Returns the live groups and live notes in their manual order, pinned notes first. The ETag is the user's sync revision, so a matching
    ///     <c>If-None-Match</c> gets 304 without a body.
    /// </summary>
    [HttpGet]
    [ProducesResponseType<WidgetResponse>(StatusCodes.Status200OK, MediaTypeNames.Application.Json)]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    public async Task<IActionResult> Get(CancellationToken cancellationToken = default)
    {
        var userId = User.GetUserId() ?? throw new InvalidOperationException("The request has no authenticated user.");

        // One snapshot, so the ETag matches the data
        await using var transaction = await db.Database.BeginDeferredTransactionAsync(cancellationToken);

        var revision = await db.Users
                               .Where(u => u.Id == userId)
                               .Select(u => (long?) u.SyncRevision)
                               .FirstOrDefaultAsync(cancellationToken);

        if (revision is null)
            return StatusCode(StatusCodes.Status401Unauthorized, new ErrorResponse { Code = ErrorCodes.Unauthorized });

        var etag    = new EntityTagHeaderValue($"\"{revision}\"");
        var headers = Response.GetTypedHeaders();
        headers.ETag         = etag;
        headers.CacheControl = new() { NoCache = true };

        if (Request.GetTypedHeaders().IfNoneMatch.Any(t => t.Equals(EntityTagHeaderValue.Any) || t.Compare(etag, false)))
            return StatusCode(StatusCodes.Status304NotModified);

        var groups = await db.Groups
                             .Where(g => g.UserId == userId && g.DeletedAt == null)
                             .ToListAsync(cancellationToken);

        var notes = await db.Notes
                            .Include(n => n.Entries)
                            .Where(n => n.UserId == userId && n.DeletedAt == null)
                            .ToListAsync(cancellationToken);

        return Ok(new WidgetResponse
        {
            Revision = revision.Value,

            // The sort keys are base62, so they compare ordinally
            Groups = groups.OrderBy(g => g.SortKey, StringComparer.Ordinal)
                           .ThenBy(g => g.Id)
                           .Select(ToGroupData)
                           .ToArray(),
            Notes = notes.OrderByDescending(n => n.Pinned)
                         .ThenBy(n => n.SortKey, StringComparer.Ordinal)
                         .ThenBy(n => n.Id)
                         .Select(ToNoteData)
                         .ToArray()
        });
    }

    private static WidgetNoteData ToNoteData(NoteDbo note)
        => new()
        {
            Id      = note.Id,
            GroupId = note.GroupId,
            Type    = note.Type,
            Title   = note.Title,
            Pinned  = note.Pinned,
            Text    = note.Text,
            Items   = SyncMaps.ToItemData(note)
        };

    private static WidgetGroupData ToGroupData(GroupDbo group)
        => new()
        {
            Id             = group.Id,
            Name           = group.Name,
            HiddenFromHome = group.HiddenFromHome
        };
}