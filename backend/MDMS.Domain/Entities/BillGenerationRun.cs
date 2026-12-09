namespace MDMS.Domain.Entities;

public sealed class BillGenerationRun
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public DateOnly BillingMonth { get; set; }
    public int EligibleCount { get; set; }
    public int GeneratedCount { get; set; }
    public int ExistingCount { get; set; }
    public int SkippedCount { get; set; }
    public string? SkippedMetersJson { get; set; }
    public Guid? TriggeredByUserId { get; set; }
    public DateTimeOffset GeneratedAt { get; set; } = DateTimeOffset.UtcNow;

    public User? TriggeredByUser { get; set; }
}
