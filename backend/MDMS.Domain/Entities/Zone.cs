using MDMS.Domain.Enums;

namespace MDMS.Domain.Entities;

public sealed class Zone
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string Pincode { get; set; } = string.Empty;
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
    public string? Description { get; set; }
    public Guid? AdminUserId { get; set; }
    public ZoneStatus Status { get; set; } = ZoneStatus.Active;
    public uint Version { get; set; }

    public User? AdminUser { get; set; }
    public ICollection<User> Users { get; set; } = new List<User>();
    public ICollection<Meter> Meters { get; set; } = new List<Meter>();
    public ICollection<Alert> Alerts { get; set; } = new List<Alert>();
    public ICollection<ZoneSettings> Settings { get; set; } = new List<ZoneSettings>();
}
