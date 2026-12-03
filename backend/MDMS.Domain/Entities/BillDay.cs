namespace MDMS.Domain.Entities;

public sealed class BillDay
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BillId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Reading { get; set; }
    public decimal Consumption { get; set; }
    public decimal Cost { get; set; }

    public Bill? Bill { get; set; }
}
