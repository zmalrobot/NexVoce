using NexVoce.Domain.Enums;

namespace NexVoce.Domain.Contracts;

public class AiProviderConfig
{
    public AiProviderType ProviderType { get; set; } = AiProviderType.GoogleAi;
    public string GoogleApiKey { get; set; } = string.Empty;
    public string GoogleModel { get; set; } = "gemini-2.5-flash";
    public int GoogleMaxConcurrency { get; set; } = 3;

    public string StrataEndpoint { get; set; } = "http://localhost:8080/v1";
    public string StrataApiKey { get; set; } = string.Empty;
    public string StrataModel { get; set; } = string.Empty;
    public int StrataMaxConcurrency { get; set; } = 1;

    public string CustomExtractionPrompt { get; set; } = DefaultExtractionPrompt;

    // Video extraction settings
    public double VideoFps { get; set; } = 1.0;
    public double VideoSceneThreshold { get; set; } = 0.25;
    public int VideoMaxFrames { get; set; } = 60;

    public int ActiveMaxConcurrency => ProviderType == AiProviderType.GoogleAi
        ? Math.Clamp(GoogleMaxConcurrency, 1, 10)
        : Math.Clamp(StrataMaxConcurrency, 1, 4);

    public string ActiveModel => ProviderType == AiProviderType.GoogleAi
        ? GoogleModel
        : StrataModel;

    public const string DefaultExtractionPrompt = """
        Sei un assistente specializzato nella lettura di pagine dell'agenda giornaliera cartacea (Continental) di un'azienda di autotrasporti italiana.
        Analizza l'immagine e restituisci SOLO un oggetto JSON valido (senza markdown né testo extra) con questa struttura:
        {
          "classification": "Trip" | "MonthlySummary" | "MixedTripAndSummary" | "Ignore",
          "confidence": 0.0-1.0,
          "notes": "eventuali note su correzioni a penna o dubbi",
          "trip": {
            "date": "YYYY-MM-DD",
            "deliveryNotesRaw": "B.N° <numero iniziale di 9 cifre> AL <ultime 2 o 3 cifre>",
            "routeRaw": "località separate da +, mantenendo indicazioni come 2 CONS o 2 CNS",
            "amount": 1500.00
          },
          "monthlySummary": {
            "monthLabel": "es. SETTEMBRE",
            "tripCount": 11,
            "totalSubtotal": 16660.00
          }
        }
        Regole di classificazione e lettura:
        - Se la pagina contiene note personali/domestiche (es. DOMOTICA, appuntamenti privati) usa "Ignore" e imposta trip=null.
        - Se la pagina contiene solo un riepilogo mensile (elenco date=importi + totale mese) usa "MonthlySummary" e compila "monthlySummary".
        - Se la pagina è divisa in 2 colonne con un viaggio del giorno a sinistra e un riepilogo mensile a destra usa "MixedTripAndSummary" e compila entrambi "trip" e "monthlySummary" (verifica che "trip.amount" coincida con la riga di quel giorno nel riepilogo a destra).
        - Data: leggi giorno, mese e anno dall'intestazione stampata in alto sulla pagina agenda (formato YYYY-MM-DD).
        - Bolle (B.N°): il numero iniziale ha SEMPRE esattamente 9 cifre (es. inizia per 8126 seguito da altre 5 cifre, MAI 10 cifre), seguito da "AL" e le ultime 2 o 3 cifre finali. Non inventare cifre non presenti sulla pagina.
        - Attenzione alla grafia italiana a mano: la cifra "7" scritta con la barretta orizzontale può somigliare a un "4" (controlla molto attentamente importi come 1750 vs 1450 e cifre delle bolle come 7003, 7450, 732).
        - Se una parola, cifra o prezzo è barrato/cancellato e riscritto a penna accanto o sopra, usa SOLO il valore corretto riscritto (ignora la parola barrata).
        - Ignora annotazioni interne non fatturabili come "Km 1050", "GAS 600", "GAS 6200", spunte (V/✓) e cerchiature.
        - Toponimi di riferimento abituali (Marche, Abruzzo, Molise, Emilia-Romagna) per disambiguare la grafia a mano: Macerata, Civitanova, Ancarano, Città Sant'Angelo, Aquila, Castel di Sangro, Pescara, Martinsicuro, Roseto, Lanciano, Chieti Scalo, Sulmona, Bazzano, Montesilvano, Fermignano, Monteprandone, Giulianova, Avezzano, Ravenna, Fano, Jesi, Piediripa, Tolentino, Ascoli, San Benedetto del Tronto, Isernia, Camerano, Ancona, Pergola, Magliano dei Marsi, Teramo, Ortona, Grottammare, Campobasso, Termoli, Atessa, Villamagna, Frosolone.
        - Per i campi non applicabili imposta null.
        """;
}

public class AiExtractionResult
{
    public AiPageClassification Classification { get; set; } = AiPageClassification.Unknown;
    public double Confidence { get; set; }
    public string? Notes { get; set; }
    public AiTripData? Trip { get; set; }
    public AiMonthlySummaryData? MonthlySummary { get; set; }
    public string RawResponse { get; set; } = string.Empty;
}

public class AiTripData
{
    public string? Date { get; set; }
    public string? DeliveryNotesRaw { get; set; }
    public string? RouteRaw { get; set; }
    public decimal? Amount { get; set; }
}

public class AiMonthlySummaryData
{
    public string? MonthLabel { get; set; }
    public int? TripCount { get; set; }
    public decimal? TotalSubtotal { get; set; }
}

public class StorageConfig
{
    public string UploadsPath { get; set; } = "data/uploads";
    public string ProcessingPath { get; set; } = "data/processing";
    public string ExportsPath { get; set; } = "data/exports";
}

public class AppPreferences
{
    public string DefaultLanguage { get; set; } = "it";
    public bool DefaultDarkMode { get; set; }
}

public record AiConnectionTestResult(bool Success, string Message, List<string>? AvailableModels = null);
