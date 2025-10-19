using Microsoft.AspNetCore.Authorization;

namespace student_room_finder_api.Authorization;

public class RoleRequirement : IAuthorizationRequirement
{
  public string[] AllowedRoles { get; }

  public RoleRequirement(params string[] allowedRoles)
  {
    AllowedRoles = allowedRoles;
  }
}

