using Notes.API.Models.Connections;
using Notes.Persistence.Models.Enums;

namespace Notes.API.Mcp;

/// <summary>
///     The action a connection needs for a tool. Every tool must have this attribute: without an action any connection may use it, without the attribute none may.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class ToolAccessAttribute : Attribute
{
    /// <summary>
    ///     When given, the connection also needs at least one of these.
    /// </summary>
    public ConnectionAction[] AndOneOf { get; set; } = [];

    private readonly ConnectionAction? _action;

    public ToolAccessAttribute()
    {
    }

    public ToolAccessAttribute(ConnectionAction action)
    {
        _action = action;
    }

    public bool IsAllowed(ConnectorAccess access)
        => (_action is not {} action || access.Can(action)) && (AndOneOf.Length == 0 || AndOneOf.Any(access.Can));
}