using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NexVoce.Domain.Contracts;
using NexVoce.Domain.Entities;
using NexVoce.Domain.Enums;
using NexVoce.Domain.Services;
using NexVoce.Infrastructure.Ai;
using NexVoce.Infrastructure.Data;

namespace NexVoce.Infrastructure.Services;

public interface IFlatRateExpenseService
{
    Task<List<FlatRateExpenseSummary>> ListAsync(int? year = null, int? clientId = null, string? search = null, CancellationToken ct = default);
    Task<int> CountExistingAsync(int year, int clientId, CancellationToken ct = default);
    Task<FlatRateExpenseSummary?> GetByIdAsync(int id, CancellationToken ct = default);
    Task<FlatRateGenerationResult> GenerateAsync(
        FlatRateGenerateRequest request,
        IProgress<FlatRateGenerationProgress>? progress = null,
        CancellationToken ct = default);
    Task<FlatRateExpenseSummary> SaveAsync(FlatRateExpenseSummary summary, CancellationToken ct = default);
    Task DeleteAsync(int id, CancellationToken ct = default);
}

public class FlatRateExpenseService(
    IDbContextFactory<NexVoceDbContext> dbFactory,
    ISystemSettingsService settingsService,
    IAiProviderClient aiClient,
    ILogger<FlatRateExpenseService> logger) : IFlatRateExpenseService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly string[] ItalianMonths =
    [
        "", "Gennaio", "Febbraio", "Marzo", "Aprile", "Maggio", "Giugno",
        "Luglio", "Agosto", "Settembre", "Ottobre", "Novembre", "Dicembre"
    ];

    private const string SystemPromptTemplate = """
        Sei un assistente contabile italiano specializzato nel "Prospetto della deduzione forfettaria" per autotrasportatori (art. 66 c. 5 TUIR).
        Riceverai un JSON con le righe viaggio estratte dalle fatture di un singolo mese e la località di partenza.
        Per ogni elemento restituisci ESCLUSIVAMENTE un oggetto JSON valido con questa struttura:
        {
          "items": [
            {
              "index": 0,
              "include": true,
              "destination": "Pescara",
              "province": "PE",
              "days": 2,
              "zoneTier": "standard",
              "notes": ""
            }
          ]
        }

        Regole tassative:
        1. "index" deve corrispondere esattamente all'indice ricevuto in input.
        2. "include": true se la riga rappresenta un viaggio di autotrasporto su strada ammissibile a deduzione forfettaria (SEMPRE true se "ddt" non è vuoto, anche se la tratta è incompleta); false SOLO se non c'è DDT ed è una voce puramente accessoria/amministrativa senza viaggio.
        3. "destination": estrai la SINGOLA località principale / più lontana della tratta (stile prospetto 2014/2015, es. "Pescara", "L'Aquila", "Giulianova", "Martinsicuro", "Sulmona", "Campobasso", "Ascoli Piceno", "Frosinone"). Correggi eventuali refusi di scrittura (es. "Acquila" -> "L'Aquila", "Giuglianova" -> "Giulianova", "Rosteto" -> "Roseto"). Mai includere prefissi di partenza o "(2 SC)".
        4. "province": sigla provincia italiana esatta di 2 lettere MAIUSCOLE corrispondente alla destinazione scelta (es. "PE", "AQ", "TE", "CH", "AP", "MC", "AN", "CB", "RM", "FR", "BO", "FE", "PD", "RO").
        5. "days" (Gg): numero intero 1, 2 o 3 che stima i giorni di trasferta dalla località di partenza in base a distanza, numero di scarichi/tappe e distanza temporale fino al viaggio successivo (nextTripGapDays):
           - Non superare mai nextTripGapDays se valorizzato (es. se nextTripGapDays == 1 allora days=1; se nextTripGapDays == 2 allora days<=2).
           - Viaggi brevi in giornata (Veneto, Emilia-Romagna, Marche/Abruzzo con 1-3 tappe): 1.
           - Viaggi standard multi-tappa verso Marche, Abruzzo, Molise, Umbria, Lazio (con nextTripGapDays >= 2): 2.
           - Usa 3 SOLO in casi eccezionali di tratte molto lunghe verso Sud/Isole (Campania, Puglia, Basilicata, Calabria, Sicilia) con nextTripGapDays >= 3.
        6. "zoneTier": "bordering" se la provincia di destinazione è in Veneto, Trentino-Alto Adige, Friuli-Venezia Giulia, Lombardia o Emilia-Romagna; altrimenti "standard".
        7. "notes": breve motivazione (max 80 caratteri) solo se c'è ambiguità o esclusione, altrimenti "".
        Rispondi SOLO con il JSON, senza testo aggiuntivo o markdown.
        """;

    public async Task<List<FlatRateExpenseSummary>> ListAsync(
        int? year = null,
        int? clientId = null,
        string? search = null,
        CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var query = db.FlatRateExpenseSummaries
            .AsNoTracking()
            .Include(s => s.Client)
            .AsQueryable();

        if (year.HasValue)
            query = query.Where(s => s.Year == year.Value);

        if (clientId.HasValue)
            query = query.Where(s => s.ClientId == clientId.Value);

        var items = await query
            .OrderByDescending(s => s.Year)
            .ThenByDescending(s => s.CreatedAtUtc)
            .ToListAsync(ct);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            items = items.Where(s =>
                (s.Client?.Name?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (s.VersionLabel?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (s.Notes?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (s.DepartureLocation?.Contains(term, StringComparison.OrdinalIgnoreCase) ?? false) ||
                s.Year.ToString(CultureInfo.InvariantCulture).Contains(term, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        return items;
    }

    public async Task<int> CountExistingAsync(int year, int clientId, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.FlatRateExpenseSummaries
            .AsNoTracking()
            .CountAsync(s => s.Year == year && s.ClientId == clientId, ct);
    }

    public async Task<FlatRateExpenseSummary?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        return await db.FlatRateExpenseSummaries
            .AsNoTracking()
            .Include(s => s.Client)
            .Include(s => s.Lines.OrderBy(l => l.Month).ThenBy(l => l.SortOrder).ThenBy(l => l.Id))
            .FirstOrDefaultAsync(s => s.Id == id, ct);
    }

    public async Task<FlatRateGenerationResult> GenerateAsync(
        FlatRateGenerateRequest request,
        IProgress<FlatRateGenerationProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (request.Year < 2000 || request.Year > 2100)
            return new FlatRateGenerationResult(false, null, Error: "Anno non valido.");

        if (request.ClientId <= 0)
            return new FlatRateGenerationResult(false, null, Error: "Seleziona un cliente valido.");

        progress?.Report(new FlatRateGenerationProgress(5, "Caricamento fatture del cliente...", 0, 0));

        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var client = await db.Clients.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.ClientId, ct);
        if (client is null)
            return new FlatRateGenerationResult(false, null, Error: "Cliente non trovato.");

        var allowedStatuses = request.IncludeDraftInvoices
            ? new[] { InvoiceStatus.Completed, InvoiceStatus.Draft }
            : new[] { InvoiceStatus.Completed };

        var invoices = await db.Invoices
            .AsNoTracking()
            .Include(i => i.Lines)
            .Where(i => i.ClientId == request.ClientId && allowedStatuses.Contains(i.Status))
            .ToListAsync(ct);

        // Deterministic extraction & filtering by trip date year (fallback to invoice IssueDateUtc)
        var candidates = new List<TripCandidate>();
        foreach (var inv in invoices)
        {
            foreach (var line in inv.Lines.OrderBy(l => l.SortOrder).ThenBy(l => l.Id))
            {
                var effectiveUtc = line.TripDateUtc ?? inv.IssueDateUtc;
                if (effectiveUtc.Kind != DateTimeKind.Utc)
                    effectiveUtc = DateTime.SpecifyKind(effectiveUtc, DateTimeKind.Utc);

                var localDt = FlatRateExpenseCalculator.ConvertUtcToClientLocal(effectiveUtc, client.TimeZoneId);
                if (localDt.Year != request.Year)
                    continue;

                var ddt = FlatRateExpenseCalculator.ExtractFirstDeliveryNoteNumber(
                    line.DeliveryNotesExpanded, line.DeliveryNotesRaw, line.Description);
                var rawRoute = FlatRateExpenseCalculator.ExtractRawRoute(line.RouteText, line.Description);
                var fallbackDest = FlatRateExpenseCalculator.ExtractFallbackDestination(rawRoute);

                candidates.Add(new TripCandidate
                {
                    InvoiceId = inv.Id,
                    InvoiceLineId = line.Id,
                    InvoiceNumber = inv.InvoiceNumber,
                    ItemName = line.ItemName,
                    Description = line.Description,
                    TripDateUtc = effectiveUtc,
                    LocalDate = DateOnly.FromDateTime(localDt),
                    Month = localDt.Month,
                    DeliveryNoteNumber = ddt,
                    RawRoute = rawRoute,
                    FallbackDestination = fallbackDest
                });
            }
        }

        candidates = candidates
            .OrderBy(c => c.LocalDate)
            .ThenBy(c => c.InvoiceId)
            .ThenBy(c => c.InvoiceLineId)
            .ToList();

        // Compute calendar gap to the next trip (for realistic Gg estimation)
        for (var i = 0; i < candidates.Count; i++)
        {
            if (i + 1 < candidates.Count)
            {
                var gap = candidates[i + 1].LocalDate.DayNumber - candidates[i].LocalDate.DayNumber;
                candidates[i].NextTripGapDays = Math.Max(0, gap);
            }
            else
            {
                candidates[i].NextTripGapDays = null;
            }
        }

        var departure = string.IsNullOrWhiteSpace(request.DepartureLocation)
            ? (client.City ?? string.Empty).Trim().ToUpperInvariant()
            : request.DepartureLocation.Trim();

        var summary = new FlatRateExpenseSummary
        {
            Year = request.Year,
            ClientId = request.ClientId,
            VersionLabel = string.IsNullOrWhiteSpace(request.VersionLabel) ? null : request.VersionLabel.Trim(),
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
            DepartureLocation = departure,
            IncludeDraftInvoices = request.IncludeDraftInvoices,
            RateMode = request.RateMode,
            DailyRate = Math.Max(0m, request.DailyRate),
            BorderingRegionDailyRate = Math.Max(0m, request.BorderingRegionDailyRate),
            CurrencyCode = string.IsNullOrWhiteSpace(client.DefaultCurrencyCode) ? "EUR" : client.DefaultCurrencyCode,
            CreatedByUserId = request.CreatedByUserId,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        };

        var warnings = new List<string>();
        var aiUsed = false;

        if (candidates.Count == 0)
        {
            warnings.Add($"Nessuna riga fattura trovata per {client.Name} nell'anno {request.Year} con i filtri selezionati.");
            progress?.Report(new FlatRateGenerationProgress(90, "Salvataggio riassunto vuoto...", 0, 0));
        }
        else
        {
            AiProviderConfig? aiConfig = null;
            if (request.UseAiEnrichment)
            {
                aiConfig = await settingsService.GetAiConfigAsync(ct);
                var canCallAi = aiConfig.ProviderType == AiProviderType.GoogleAi
                    ? !string.IsNullOrWhiteSpace(aiConfig.GoogleApiKey)
                    : !string.IsNullOrWhiteSpace(aiConfig.StrataEndpoint);

                if (!canCallAi)
                {
                    warnings.Add("Provider AI non configurato: applicata estrazione deterministica (puoi modificare manualmente destinazione, provincia e giorni).");
                    aiConfig = null;
                }
                else
                {
                    var modelName = aiConfig.ProviderType == AiProviderType.GoogleAi ? aiConfig.GoogleModel : aiConfig.StrataModel;
                    summary.AiProviderInfo = $"{aiConfig.ProviderType} · {modelName}";
                }
            }

            var monthGroups = candidates
                .GroupBy(c => c.Month)
                .OrderBy(g => g.Key)
                .ToList();

            var totalMonths = monthGroups.Count;
            var completedMonths = 0;

            foreach (var group in monthGroups)
            {
                ct.ThrowIfCancellationRequested();

                var monthNum = group.Key;
                var monthName = monthNum is >= 1 and <= 12 ? ItalianMonths[monthNum] : monthNum.ToString(CultureInfo.InvariantCulture);
                var pct = 10 + (int)Math.Round((double)completedMonths / Math.Max(1, totalMonths) * 75.0);
                progress?.Report(new FlatRateGenerationProgress(
                    pct,
                    aiConfig is not null
                        ? $"Analisi AI {monthName} {request.Year} ({group.Count()} righe)..."
                        : $"Elaborazione deterministica {monthName} {request.Year}...",
                    completedMonths,
                    totalMonths));

                var monthList = group.ToList();
                Dictionary<int, AiEnrichedTripItem>? aiMap = null;

                if (aiConfig is not null)
                {
                    try
                    {
                        aiMap = await EnrichMonthWithAiAsync(aiConfig, departure, monthName, request.Year, monthList, ct);
                        aiUsed = true;
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        logger.LogWarning(ex, "AI enrichment failed for flat-rate summary month {Month}/{Year}; falling back deterministically.", monthNum, request.Year);
                        warnings.Add($"Mese {monthName}: fallback deterministico ({Truncate(ex.Message, 140)}).");
                    }
                }

                for (var idx = 0; idx < monthList.Count; idx++)
                {
                    var c = monthList[idx];
                    AiEnrichedTripItem? aiItem = null;
                    aiMap?.TryGetValue(idx, out aiItem);

                    if (aiItem is not null && aiItem.Include == false && string.IsNullOrWhiteSpace(c.DeliveryNoteNumber))
                    {
                        // AI classified this row as non-trip ancillary charge (only when no DDT is present)
                        continue;
                    }

                    var aiDest = aiItem?.Destination?.Trim();
                    if (string.Equals(aiDest, "km", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(aiDest, "forfait", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(aiDest, "consegna", StringComparison.OrdinalIgnoreCase))
                    {
                        aiDest = null;
                    }

                    var dest = !string.IsNullOrWhiteSpace(aiDest)
                        ? aiDest
                        : c.FallbackDestination;

                    var prov = FlatRateExpenseCalculator.NormalizeProvinceForDestination(dest, aiItem?.Province);

                    var days = aiItem?.Days is >= 1 and <= 5 ? aiItem.Days.Value : 1;
                    // Guard: never exceed calendar gap to next trip when gap >= 1
                    if (c.NextTripGapDays is > 0 && days > c.NextTripGapDays.Value)
                        days = c.NextTripGapDays.Value;

                    var tier = FlatRateZoneTier.Standard;
                    if (request.RateMode == FlatRateRateMode.TwoTierRegional)
                    {
                        if (!string.IsNullOrWhiteSpace(prov))
                        {
                            tier = FlatRateExpenseCalculator.InferZoneTierFromProvince(prov);
                        }
                        else if (string.Equals(aiItem?.ZoneTier, "bordering", StringComparison.OrdinalIgnoreCase))
                        {
                            tier = FlatRateZoneTier.BorderingRegion;
                        }
                    }

                    summary.Lines.Add(new FlatRateExpenseLine
                    {
                        SourceInvoiceId = c.InvoiceId,
                        SourceInvoiceLineId = c.InvoiceLineId,
                        SourceInvoiceNumber = c.InvoiceNumber,
                        Month = c.Month,
                        TripDateUtc = c.TripDateUtc,
                        Destination = dest,
                        Province = prov,
                        Days = days,
                        ZoneTier = tier,
                        DeliveryNoteNumber = c.DeliveryNoteNumber,
                        RawRoute = c.RawRoute,
                        IsAiEstimated = aiItem is not null,
                        AiNotes = string.IsNullOrWhiteSpace(aiItem?.Notes) ? null : aiItem.Notes.Trim()
                    });
                }

                completedMonths++;
            }
        }

        summary.UsedAiEnrichment = aiUsed;
        summary.AiWarning = warnings.Count > 0 ? string.Join(" ", warnings.Distinct()) : null;

        // Deterministic mathematical calculation of all deductions and totals
        FlatRateExpenseCalculator.Recalculate(summary, inferTierFromProvince: false);

        progress?.Report(new FlatRateGenerationProgress(95, "Salvataggio riassunto su database...", 0, 0));

        db.FlatRateExpenseSummaries.Add(summary);
        await db.SaveChangesAsync(ct);

        summary.Client = client;
        progress?.Report(new FlatRateGenerationProgress(100, "Riassunto generato con successo.", 0, 0));

        return new FlatRateGenerationResult(true, summary, Warning: summary.AiWarning);
    }

    public async Task<FlatRateExpenseSummary> SaveAsync(FlatRateExpenseSummary summary, CancellationToken ct = default)
    {
        FlatRateExpenseCalculator.Recalculate(summary, inferTierFromProvince: false);
        summary.UpdatedAtUtc = DateTime.UtcNow;

        await using var db = await dbFactory.CreateDbContextAsync(ct);

        if (summary.Id == 0)
        {
            summary.CreatedAtUtc = DateTime.UtcNow;
            summary.Client = null;
            foreach (var l in summary.Lines)
                l.Summary = null;

            db.FlatRateExpenseSummaries.Add(summary);
            await db.SaveChangesAsync(ct);
            return await GetByIdAsync(summary.Id, ct) ?? summary;
        }

        var existing = await db.FlatRateExpenseSummaries
            .Include(s => s.Lines)
            .FirstOrDefaultAsync(s => s.Id == summary.Id, ct)
            ?? throw new InvalidOperationException($"Riassunto spese forfettarie #{summary.Id} non trovato.");

        existing.Year = summary.Year;
        existing.ClientId = summary.ClientId;
        existing.VersionLabel = string.IsNullOrWhiteSpace(summary.VersionLabel) ? null : summary.VersionLabel.Trim();
        existing.Notes = string.IsNullOrWhiteSpace(summary.Notes) ? null : summary.Notes.Trim();
        existing.DepartureLocation = (summary.DepartureLocation ?? string.Empty).Trim();
        existing.IncludeDraftInvoices = summary.IncludeDraftInvoices;
        existing.RateMode = summary.RateMode;
        existing.DailyRate = Math.Max(0m, summary.DailyRate);
        existing.BorderingRegionDailyRate = Math.Max(0m, summary.BorderingRegionDailyRate);
        existing.CurrencyCode = string.IsNullOrWhiteSpace(summary.CurrencyCode) ? "EUR" : summary.CurrencyCode;
        existing.TotalTrips = summary.TotalTrips;
        existing.TotalDays = summary.TotalDays;
        existing.TotalDeduction = summary.TotalDeduction;
        existing.UpdatedAtUtc = DateTime.UtcNow;

        db.FlatRateExpenseLines.RemoveRange(existing.Lines);
        existing.Lines.Clear();

        foreach (var line in summary.Lines)
        {
            existing.Lines.Add(new FlatRateExpenseLine
            {
                SummaryId = existing.Id,
                SourceInvoiceId = line.SourceInvoiceId,
                SourceInvoiceLineId = line.SourceInvoiceLineId,
                SourceInvoiceNumber = line.SourceInvoiceNumber,
                Month = line.Month,
                SortOrder = line.SortOrder,
                TripDateUtc = line.TripDateUtc.Kind == DateTimeKind.Utc
                    ? line.TripDateUtc
                    : DateTime.SpecifyKind(line.TripDateUtc, DateTimeKind.Utc),
                Destination = (line.Destination ?? string.Empty).Trim(),
                Province = (line.Province ?? string.Empty).Trim().ToUpperInvariant(),
                ArrivalNote = string.IsNullOrWhiteSpace(line.ArrivalNote) ? null : line.ArrivalNote.Trim(),
                Days = Math.Max(1, line.Days),
                ZoneTier = line.ZoneTier,
                DailyRateApplied = line.DailyRateApplied,
                DeductionAmount = line.DeductionAmount,
                DeliveryNoteNumber = (line.DeliveryNoteNumber ?? string.Empty).Trim(),
                RawRoute = line.RawRoute,
                IsAiEstimated = line.IsAiEstimated,
                AiNotes = line.AiNotes
            });
        }

        await db.SaveChangesAsync(ct);
        return await GetByIdAsync(existing.Id, ct) ?? existing;
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var existing = await db.FlatRateExpenseSummaries.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (existing is not null)
        {
            db.FlatRateExpenseSummaries.Remove(existing);
            await db.SaveChangesAsync(ct);
        }
    }

    private async Task<Dictionary<int, AiEnrichedTripItem>> EnrichMonthWithAiAsync(
        AiProviderConfig aiConfig,
        string departureLocation,
        string monthName,
        int year,
        List<TripCandidate> monthTrips,
        CancellationToken ct)
    {
        var payload = new
        {
            departureLocation = string.IsNullOrWhiteSpace(departureLocation) ? "Italia" : departureLocation,
            month = monthName,
            year,
            trips = monthTrips.Select((t, idx) => new
            {
                index = idx,
                date = t.LocalDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                nextTripGapDays = t.NextTripGapDays,
                itemName = t.ItemName,
                ddt = t.DeliveryNoteNumber,
                rawRoute = t.RawRoute,
                description = t.Description
            })
        };

        var userPrompt = JsonSerializer.Serialize(payload);
        var rawResponse = await aiClient.CompleteJsonAsync(aiConfig, SystemPromptTemplate, userPrompt, ct);
        var json = AiProviderClient.ExtractJsonBlock(rawResponse);

        var parsed = JsonSerializer.Deserialize<AiBatchResponse>(json, JsonOptions)
            ?? throw new InvalidOperationException("Risposta JSON non valida dal modello AI.");

        var map = new Dictionary<int, AiEnrichedTripItem>();
        if (parsed.Items is not null)
        {
            foreach (var item in parsed.Items)
            {
                map[item.Index] = item;
            }
        }

        return map;
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max] + "...";

    private sealed class TripCandidate
    {
        public int InvoiceId { get; set; }
        public int InvoiceLineId { get; set; }
        public string InvoiceNumber { get; set; } = string.Empty;
        public string ItemName { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public DateTime TripDateUtc { get; set; }
        public DateOnly LocalDate { get; set; }
        public int Month { get; set; }
        public int? NextTripGapDays { get; set; }
        public string DeliveryNoteNumber { get; set; } = string.Empty;
        public string RawRoute { get; set; } = string.Empty;
        public string FallbackDestination { get; set; } = string.Empty;
    }

    private sealed class AiBatchResponse
    {
        public List<AiEnrichedTripItem>? Items { get; set; }
    }

    private sealed class AiEnrichedTripItem
    {
        public int Index { get; set; }
        public bool? Include { get; set; }
        public string? Destination { get; set; }
        public string? Province { get; set; }
        public int? Days { get; set; }
        public string? ZoneTier { get; set; }
        public string? Notes { get; set; }
    }
}
