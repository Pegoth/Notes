using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Notes.API.Models.Configs;
using Notes.API.Models.Responses;

namespace Notes.API.Utils;

/// <summary>
///     Answers 404 while AI apps can't connect (<c>Mcp:Enabled</c>). It runs before the controller is created, whose services may not be registered then.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class McpOnlyAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        if (context.HttpContext.RequestServices.GetRequiredService<McpConfig>().Enabled is not true)
            context.Result = new NotFoundObjectResult(new ErrorResponse { Code = ErrorCodes.NotFound });
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
