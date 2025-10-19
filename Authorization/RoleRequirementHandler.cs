using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;

namespace student_room_finder_api.Authorization;

public class RoleRequirementHandler : AuthorizationHandler<RoleRequirement>
{
  protected override Task HandleRequirementAsync(
    AuthorizationHandlerContext context,
    RoleRequirement requirement)
  {
    if (!context.User.Identity?.IsAuthenticated ?? true)
    {
      return Task.CompletedTask;
    }

    var userRoles = context.User.Claims
      .Where(c => c.Type == ClaimTypes.Role)
      .Select(c => c.Value)
      .ToList();

    if (userRoles.Any(role => requirement.AllowedRoles.Contains(role)))
    {
      context.Succeed(requirement);
    }

    return Task.CompletedTask;
  }
}

