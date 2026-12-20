using NexVoce.Domain.Entities;

namespace NexVoce.Domain.Services;

public record InvoiceCalculationResult(
    decimal Subtotal,
    decimal DiscountValue,
    decimal DiscountedSubtotal,
    decimal SurchargeValue,
    decimal SurchargePercentValue,
    decimal TaxableFinal,
    decimal VatAmount,
    decimal TotalAmount);

public static class InvoiceCalculator
{
    /// <summary>
    /// Exact fiscal invariant from AGENTS.md / InvoicePlane.php:
    /// 1. Subtotale = somma(righe)
    /// 2. Scontato = Subtotale - (Subtotale * Sconto% / 100) + Euro_di_arrotondamento
    /// 3. Imponibile_finale = (Scontato + Maggiorazione_valore) * (1 + Maggiorazione_percentuale / 100)
    /// 4. IVA = Imponibile_finale * Aliquota_IVA% / 100
    /// 5. Totale = Imponibile_finale + IVA
    /// </summary>
    public static InvoiceCalculationResult Calculate(Invoice invoice)
    {
        decimal subtotal = 0m;
        foreach (var line in invoice.Lines)
        {
            line.LineTotal = Round2(line.Quantity * line.UnitPrice);
            subtotal += line.LineTotal;
        }
        subtotal = Round2(subtotal);

        var discountValue = Round2(subtotal * invoice.DiscountPercent / 100m);
        var discounted = Round2(subtotal - discountValue + invoice.RoundingEuro - invoice.DiscountAmount);

        var afterSurchargeValue = Round2(discounted + invoice.SurchargeValue);
        var surchargePercentValue = Round2(afterSurchargeValue * invoice.SurchargePercent / 100m);
        var taxableFinal = Round2(afterSurchargeValue + surchargePercentValue);

        var vatAmount = Round2(taxableFinal * invoice.VatRatePercent / 100m);
        var totalAmount = Round2(taxableFinal + vatAmount);

        invoice.Subtotal = subtotal;
        invoice.DiscountValueCalculated = discountValue;
        invoice.DiscountedSubtotal = discounted;
        invoice.SurchargePercentCalculated = surchargePercentValue;
        invoice.TaxableFinal = taxableFinal;
        invoice.VatAmount = vatAmount;
        invoice.TotalAmount = totalAmount;

        return new InvoiceCalculationResult(
            subtotal,
            discountValue,
            discounted,
            invoice.SurchargeValue,
            surchargePercentValue,
            taxableFinal,
            vatAmount,
            totalAmount);
    }

    public static decimal Round2(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
