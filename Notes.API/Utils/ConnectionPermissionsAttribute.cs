using System.ComponentModel.DataAnnotations;
using Notes.API.Models.Requests.Connections.Sub;

namespace Notes.API.Utils;

/// <summary>
///     Known actions and access levels only (JSON also accepts numbers for enums), and each group at most once. Null passes, so combine it with required.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
public sealed class ConnectionPermissionsAttribute() : ValidationAttribute("The permissions are invalid.")
{
    public override bool IsValid(object? value)
        => value switch
        {
            null => true,
            ConnectionPermissionsData permissions => permissions.Actions.All(Enum.IsDefined)
                                                  && Enum.IsDefined(permissions.OtherGroups)
                                                  && Enum.IsDefined(permissions.Ungrouped)
                                                  && !permissions.Groups.ContainsNull()
                                                  && permissions.Groups.All(g => Enum.IsDefined(g.Access))
                                                  && permissions.Groups.Select(g => g.GroupId).Distinct().Count() == permissions.Groups.Length,
            _ => false
        };
}
