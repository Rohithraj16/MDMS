using MDMS.Application.Access;
using MDMS.Domain.Enums;

namespace MDMS.Tests;

internal sealed class TestCurrentUser(Role? role, Guid? userId = null, Guid? zoneId = null) : ICurrentUser
{
    public Guid? UserId { get; } = userId;
    public Role? Role { get; } = role;
    public Guid? ZoneId { get; } = zoneId;
}
