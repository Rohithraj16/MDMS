namespace MDMS.Domain.Entities;

public sealed class ZoneSettings
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ZoneId { get; set; }
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;

    public Zone? Zone { get; set; }
}
