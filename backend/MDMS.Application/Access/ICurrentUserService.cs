using MDMS.Domain.Enums;

namespace MDMS.Application.Access;

public interface ICurrentUserService
{
    Guid? UserId { get; }
    Role? Role { get; }
    Guid? ZoneId { get; }
}
