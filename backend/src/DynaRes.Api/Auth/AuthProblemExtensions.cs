using DynaRes.Application.Accounts;
using Microsoft.AspNetCore.Mvc;

namespace DynaRes.Api.Auth;

internal static class AuthProblemExtensions
{
    public static ObjectResult AuthProblem(this ControllerBase controller, AuthError error, IReadOnlyList<string>? messages)
    {
        var status = error switch
        {
            AuthError.InvalidCredentials => StatusCodes.Status401Unauthorized,
            AuthError.EmailNotConfirmed => StatusCodes.Status403Forbidden,
            AuthError.LockedOut => StatusCodes.Status423Locked,
            AuthError.NotFound => StatusCodes.Status404NotFound,
            AuthError.EmailTaken => StatusCodes.Status409Conflict,
            AuthError.EmailUnavailable => StatusCodes.Status503ServiceUnavailable,
            AuthError.InvalidToken when controller.RouteData.Values["action"] as string == "Refresh" => StatusCodes.Status401Unauthorized,
            _ => StatusCodes.Status400BadRequest,
        };

        var problem = new ProblemDetails
        {
            Status = status,
            Title = messages?.FirstOrDefault() ?? "The request could not be completed.",
        };
        problem.Extensions["code"] = error.ToString();
        problem.Extensions["messages"] = messages ?? [];
        return new ObjectResult(problem) { StatusCode = status };
    }
}
