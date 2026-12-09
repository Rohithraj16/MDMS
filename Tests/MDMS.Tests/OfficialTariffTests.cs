using MDMS.Application.Bills;
using Xunit;

namespace MDMS.Tests;

public sealed class OfficialTariffTests
{
    [Theory]
    [InlineData(0, 0, 50, 2.5, 52.5)]
    [InlineData(100, 350, 50, 20, 420)]
    [InlineData(101, 354.8, 50, 20.24, 425.04)]
    [InlineData(200, 830, 50, 44, 924)]
    [InlineData(201, 836, 50, 44.3, 930.3)]
    [InlineData(256, 1166, 50, 60.8, 1276.8)]
    public void CalculateBill_UsesOfficialSlabsAndTax(decimal units, decimal energy, decimal fixedCharge, decimal tax, decimal total)
    {
        var result = OfficialTariff.CalculateBill(units);

        Assert.Equal(energy, result.EnergyCharge);
        Assert.Equal(fixedCharge, result.FixedCharge);
        Assert.Equal(tax, result.Tax);
        Assert.Equal(total, result.Total);
    }

    [Fact]
    public void CalculateBill_RejectsNegativeUnits()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => OfficialTariff.CalculateBill(-1));
    }

    [Fact]
    public void GetDueDate_IsTheTwelfthOfTheFollowingMonth()
    {
        Assert.Equal(new DateOnly(2027, 1, 12), OfficialTariff.GetDueDate(new DateOnly(2026, 12, 1)));
    }
}
