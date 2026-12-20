using NexVoce.Domain.Entities;
using NexVoce.Domain.Services;

namespace NexVoce.Tests;

public class InvoiceCalculatorTests
{
    [Fact]
    public void Calculate_MatchesRealInvoice_09_26_ExactTotals()
    {
        // Real amounts from Actual/Fatture/Fattura_09_26.pdf (11 trips totaling 16,660.00)
        decimal[] tripPrices = [1550m, 1060m, 1700m, 1450m, 1000m, 1800m, 1750m, 1500m, 1500m, 1600m, 1750m];

        var invoice = new Invoice
        {
            InvoiceNumber = "09/26",
            DiscountPercent = 2m,
            VatRatePercent = 22m,
            Lines = tripPrices.Select((p, idx) => new InvoiceLine
            {
                SortOrder = idx + 1,
                ItemName = "Km",
                Quantity = 1m,
                UnitPrice = p
            }).ToList()
        };

        var result = InvoiceCalculator.Calculate(invoice);

        Assert.Equal(16660.00m, result.Subtotal);
        Assert.Equal(333.20m, result.DiscountValue);
        Assert.Equal(16326.80m, result.DiscountedSubtotal);
        Assert.Equal(16326.80m, result.TaxableFinal);
        Assert.Equal(3591.90m, result.VatAmount);
        Assert.Equal(19918.70m, result.TotalAmount);
    }

    [Fact]
    public void Calculate_AppliesRoundingAndBothSurchargesInExactOrder()
    {
        var invoice = new Invoice
        {
            DiscountPercent = 2m,
            RoundingEuro = 0.40m,
            SurchargeValue = 50m,
            SurchargePercent = 5m,
            VatRatePercent = 22m,
            Lines = [new InvoiceLine { Quantity = 1m, UnitPrice = 1000m }]
        };

        // 1. Subtotal = 1000.00
        // 2. Discounted = 1000 - 20 + 0.40 = 980.40
        // 3. After SurchargeValue = 980.40 + 50 = 1030.40
        //    SurchargePercent 5% = 51.52 -> TaxableFinal = 1081.92
        // 4. VAT 22% = 238.0224 -> 238.02
        // 5. Total = 1081.92 + 238.02 = 1319.94
        var result = InvoiceCalculator.Calculate(invoice);

        Assert.Equal(1000.00m, result.Subtotal);
        Assert.Equal(20.00m, result.DiscountValue);
        Assert.Equal(980.40m, result.DiscountedSubtotal);
        Assert.Equal(51.52m, result.SurchargePercentValue);
        Assert.Equal(1081.92m, result.TaxableFinal);
        Assert.Equal(238.02m, result.VatAmount);
        Assert.Equal(1319.94m, result.TotalAmount);
    }

    [Fact]
    public void Calculate_EmptyLines_ReturnsAllZeros()
    {
        var invoice = new Invoice { DiscountPercent = 2m, VatRatePercent = 22m };
        var result = InvoiceCalculator.Calculate(invoice);

        Assert.Equal(0m, result.Subtotal);
        Assert.Equal(0m, result.VatAmount);
        Assert.Equal(0m, result.TotalAmount);
    }
}
