using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Notes.API.Models.Configs;
using Notes.API.Models.Responses;

namespace Notes.API.Utils;

/// <summary>
///     Answers 404 while passkeys are turned off (<c>DISABLE_PASSKEYS</c>).
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class PasskeysOnlyAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        if (!context.HttpContext.RequestServices.GetRequiredService<PasskeysConfig>().Enabled)
            context.Result = new NotFoundObjectResult(new ErrorResponse { Code = ErrorCodes.NotFound });
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}