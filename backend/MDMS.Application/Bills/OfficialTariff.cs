namespace MDMS.Application.Bills;

/// <summary>The single source of truth for the Phase 3 residential tariff.</summary>
public static class OfficialTariff
{
    public const decimal FirstSlabRate = 3.50m;
    public const decimal SecondSlabRate = 4.80m;
    public const decimal ThirdSlabRate = 6.00m;
    public const decimal FixedCharge = 50m;
    public const decimal ElectricityTaxRate = 0.05m;
    public const decimal LateFee = 25m;

    public static BillCalculation CalculateBill(decimal units)
    {
        if (units < 0)
            throw new ArgumentOutOfRangeException(nameof(units), "Units cannot be negative.");

        var energy = Math.Min(units, 100m) * FirstSlabRate
            + Math.Min(Math.Max(units - 100m, 0m), 100m) * SecondSlabRate
            + Math.Max(units - 200m, 0m) * ThirdSlabRate;
        var tax = (energy + FixedCharge) * ElectricityTaxRate;
        return new BillCalculation(energy, FixedCharge, tax, decimal.Round(energy + FixedCharge + tax, 2, MidpointRounding.AwayFromZero));
    }

    public static DateOnly GetDueDate(DateOnly billingMonth) =>
        new DateOnly(billingMonth.Year, billingMonth.Month, 1).AddMonths(1).AddDays(11);
}

public sealed record BillCalculation(decimal EnergyCharge, decimal FixedCharge, decimal Tax, decimal Total);
