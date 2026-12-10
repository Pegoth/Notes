using System.Linq.Expressions;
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
    ///     Returns the live groups (alphabetically) and live notes (in their manual order). The ETag is the user's sync revision, so a matching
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
                             .Select(GetGroupMap())
                             .ToListAsync(cancellationToken);

        var notes = await db.Notes
                            .Where(n => n.UserId == userId && n.DeletedAt == null)
                            .Select(n => new
                             {
                                 n.SortKey,
                                 Note = new WidgetNoteData
                                 {
                                     Id      = n.Id,
                                     GroupId = n.GroupId,
                                     Type    = n.Type,
                                     Title   = n.Title,
                                     Text    = n.Text,
                                     Items   = SyncMaps.ToItemData(n.Items)
                                 }
                             })
                            .ToListAsync(cancellationToken);

        return Ok(new WidgetResponse
        {
            Revision = revision.Value,
            Groups = groups.OrderBy(g => g.Name, StringComparer.InvariantCultureIgnoreCase)
                           .ThenBy(g => g.Name, StringComparer.Ordinal)
                           .ThenBy(g => g.Id)
                           .ToArray(),

            // The sort keys are base62, so they compare ordinally
            Notes = notes.OrderBy(n => n.SortKey, StringComparer.Ordinal)
                         .ThenBy(n => n.Note.Id)
                         .Select(n => n.Note)
                         .ToArray()
        });
    }

    private static Expression<Func<GroupDbo, WidgetGroupData>> GetGroupMap()
        => g => new()
        {
            Id   = g.Id,
            Name = g.Name
        };
}