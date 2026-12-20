using NexVoce.Domain.Services;

namespace NexVoce.Tests;

public class AgendaNormalizerTests
{
    [Fact]
    public void ExpandDeliveryNotes_StandardRange_ExpandsCorrectly()
    {
        var result = AgendaNormalizer.ExpandDeliveryNotes("B.N° 812624662 AL 674");
        Assert.Equal("B.N.812624662/63/64/65/66/67/68/69/70/71/72/73/74", result);
    }

    [Fact]
    public void ExpandDeliveryNotes_DecadeAndHundredRollover_ExpandsCorrectly()
    {
        var res1 = AgendaNormalizer.ExpandDeliveryNotes("812627003 AL 013");
        Assert.Equal("B.N.812627003/04/05/06/07/08/09/10/11/12/13", res1);

        var res2 = AgendaNormalizer.ExpandDeliveryNotes("812624998 AL 002");
        Assert.Equal("B.N.812624998/99/00/01/02", res2);
    }

    [Fact]
    public void ExpandDeliveryNotes_WithExtraOutOfSequenceNumber_PreservesExtra()
    {
        var result = AgendaNormalizer.ExpandDeliveryNotes("B.N° 812624662 AL 664 - 812614344");
        Assert.Equal("B.N.812624662/63/64-812614344", result);
    }

    [Fact]
    public void ExpandDeliveryNotes_TwoFullNumbersSeparatedByDash_DoesNotFalselyExpandRange()
    {
        var result = AgendaNormalizer.ExpandDeliveryNotes("B.N.812614344-812614350");
        Assert.Equal("B.N.812614344-812614350", result);
    }

    [Fact]
    public void NormalizeRoute_FixesMultipleDeliveriesAndToponyms()
    {
        var raw = "Macerata 2 CNS + ROSTETO + GIUGLIANOVA (2 CONS) + Maertinsicuro + Acquila";
        var result = AgendaNormalizer.NormalizeRoute(raw);

        Assert.Equal("Partenza - Macerata (2 SC)+Roseto+Giulianova (2 SC)+Martinsicuro+L'Aquila", result);
    }

    [Fact]
    public void BuildTripDescription_ProducesThreeLineFormat()
    {
        var desc = AgendaNormalizer.BuildTripDescription(
            new DateOnly(2026, 9, 3),
            "812624980 AL 982",
            "Pescara 2 CONS");

        Assert.Equal("03/09/2026\nB.N.812624980/81/82\nPartenza - Pescara (2 SC)", desc);
    }

    [Fact]
    public void ExpandDeliveryNotes_OcrPrefixVariants_AreNormalizedCleanly()
    {
        Assert.Equal("B.N.812627003/04/05", AgendaNormalizer.ExpandDeliveryNotes("BT° 812627003 AL 005"));
        Assert.Equal("B.N.812624980/81/82", AgendaNormalizer.ExpandDeliveryNotes("BHP 812624980 AL 82"));
        Assert.Equal("B.N.812624662 AL 013", AgendaNormalizer.ExpandDeliveryNotes("BT° 812624662 AL 013"));
    }

    [Fact]
    public void NormalizeRoute_FixesCommonOcrToponymGarblings()
    {
        var result = AgendaNormalizer.NormalizeRoute("NICERATA 2 CNS + PIEDILIPA + OTUGGIANOVA + ROSSETO + MATEESILVANO");
        Assert.Equal("Partenza - Macerata (2 SC)+Piediripa+Giulianova+Roseto+Montesilvano", result);
    }

    [Fact]
    public void TryExtractLeadingDate_ExtractsDateAndStripsFirstLine()
    {
        var ok = AgendaNormalizer.TryExtractLeadingDate(
            "11/12/2026\nB.N.812634124/25\nPartenza - Pescara",
            out var date,
            out var body);

        Assert.True(ok);
        Assert.Equal(new DateOnly(2026, 12, 11), date);
        Assert.Equal("B.N.812634124/25\nPartenza - Pescara", body);
    }

    [Fact]
    public void FormatLineDescriptionForExport_PrependsDateWithoutDuplicating()
    {
        var utc = new DateTime(2026, 12, 11, 12, 0, 0, DateTimeKind.Utc);
        var formatted = AgendaNormalizer.FormatLineDescriptionForExport(utc, "B.N.812634124/25\nPartenza - Pescara", "Europe/Rome");
        Assert.Equal("11/12/2026\nB.N.812634124/25\nPartenza - Pescara", formatted);

        // Should not duplicate if description already starts with a date
        var noDup = AgendaNormalizer.FormatLineDescriptionForExport(utc, "01/01/2026\nB.N.812634124/25", "Europe/Rome");
        Assert.Equal("11/12/2026\nB.N.812634124/25", noDup);
    }
}
