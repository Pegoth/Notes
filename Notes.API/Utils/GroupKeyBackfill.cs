using Microsoft.EntityFrameworkCore;
using Notes.Persistence;

namespace Notes.API.Utils;

/// <summary>
///     Gives the groups created before the manual group order a sort key. The only place where the server makes sort keys: the clients make all others.
/// </summary>
public static class GroupKeyBackfill
{
    private const string Digits = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz";

    /// <summary>
    ///     Keys every group without one, per user in the alphabetical order the clients showed before (tombstones included). Their revisions stay: a client
    ///     updated to the manual order pulls everything once.
    /// </summary>
    /// <returns>The number of groups keyed.</returns>
    public static async Task<int> RunAsync(NotesDbContext db, CancellationToken cancellationToken = default)
    {
        var groups = await db.Groups.AsTracking().Where(g => g.SortKey == "").ToListAsync(cancellationToken);
        foreach (var userGroups in groups.GroupBy(g => g.UserId))
        {
            var index = 0;
            foreach (var group in userGroups.OrderBy(g => g.Name, StringComparer.InvariantCultureIgnoreCase)
                                            .ThenBy(g => g.Name, StringComparer.Ordinal)
                                            .ThenBy(g => g.Id))
                group.SortKey = GetKey(index++);
        }

        await db.SaveChangesAsync(cancellationToken);
        return groups.Count;
    }

    /// <summary>
    ///     The index-th integer key of the fractional-indexing format: <c>a0</c> to <c>az</c>, then <c>b00</c> to <c>bzz</c>, and so on.
    /// </summary>
    public static string GetKey(int index)
    {
        long rest     = index;
        var  length   = 1;
        long capacity = Digits.Length;
        while (rest >= capacity)
        {
            rest     -= capacity;
            capacity *= Digits.Length;
            length++;
        }

        var key = new char[length + 1];
        key[0] = (char) ('a' + length - 1);
        for (var i = length; i > 0; i--)
        {
            key[i] =  Digits[(int) (rest % Digits.Length)];
            rest   /= Digits.Length;
        }

        return new(key);
    }
}