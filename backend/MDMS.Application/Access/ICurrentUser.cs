using MDMS.Domain.Enums;

namespace MDMS.Application.Access;

public interface ICurrentUser
{
    Guid? UserId { get; }
    Role? Role { get; }
    Guid? ZoneId { get; }
}
