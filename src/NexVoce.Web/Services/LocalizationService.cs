namespace NexVoce.Web.Services;

public class LocalizationService
{
    public string CurrentLanguage { get; private set; } = "it";
    public event Action? OnLanguageChanged;

    public void SetLanguage(string lang)
    {
        var normalized = string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "it";
        if (CurrentLanguage == normalized) return;
        CurrentLanguage = normalized;
        OnLanguageChanged?.Invoke();
    }

    public void ToggleLanguage() => SetLanguage(CurrentLanguage == "it" ? "en" : "it");

    public string T(string key)
    {
        var dict = CurrentLanguage == "en" ? En : It;
        return dict.TryGetValue(key, out var val) ? val : key;
    }

    public string this[string key] => T(key);

    private static readonly Dictionary<string, string> It = new()
    {
        // Nav
        ["Nav.Dashboard"] = "Dashboard",
        ["Nav.Company"] = "Mia Azienda",
        ["Nav.Clients"] = "Clienti",
        ["Nav.Products"] = "Prodotti & KM",
        ["Nav.Components"] = "Componenti",
        ["Nav.Invoices"] = "Fatture",
        ["Nav.AiProcessing"] = "Elaborazione AI",
        ["Nav.FlatRateExpenses"] = "Spese Forfettarie",
        ["Nav.Settings"] = "Impostazioni",
        ["Nav.Logout"] = "Esci",

        // Common
        ["Common.Search"] = "Cerca fatture, clienti, prodotti...",
        ["Common.Save"] = "Salva",
        ["Common.Cancel"] = "Annulla",
        ["Common.Delete"] = "Elimina",
        ["Common.Edit"] = "Modifica",
        ["Common.Add"] = "Aggiungi",
        ["Common.New"] = "Nuovo",
        ["Common.Close"] = "Chiudi",
        ["Common.Back"] = "Indietro",
        ["Common.Next"] = "Avanti",
        ["Common.Finish"] = "Completa",
        ["Common.Actions"] = "Azioni",
        ["Common.Status"] = "Stato",
        ["Common.Active"] = "Attivo",
        ["Common.Inactive"] = "Inattivo",
        ["Common.Default"] = "Predefinito",
        ["Common.Loading"] = "Caricamento...",
        ["Common.NoData"] = "Nessun dato disponibile",
        ["Common.ConfirmDelete"] = "Confermi l'eliminazione?",
        ["Common.SavedSuccess"] = "Salvato con successo",
        ["Common.DeletedSuccess"] = "Eliminato con successo",
        ["Common.Error"] = "Si è verificato un errore",
        ["Common.ReadOnly"] = "Sola lettura (Viewer)",
        ["Common.Monitor"] = "Monitora",
        ["Common.Refresh"] = "Aggiorna",
        ["Common.Retry"] = "Riprova",
        ["Common.TestConnection"] = "Test Connessione",
        ["Common.RequiredField"] = "Campo obbligatorio",

        // Dashboard
        ["Dash.Title"] = "NexVoce Dashboard",
        ["Dash.TotalRevenue"] = "Totale Fatturato",
        ["Dash.DraftInvoices"] = "Fatture in Bozza",
        ["Dash.ProcessingAi"] = "In Elaborazione AI",
        ["Dash.Completed"] = "Completate",
        ["Dash.AiPipeline"] = "Pipeline Elaborazione AI (Background)",
        ["Dash.NoActiveJobs"] = "Nessun job AI attivo al momento",
        ["Dash.RecentInvoices"] = "Ultime Fatture",
        ["Dash.InvoiceStatuses"] = "Stati Fatture",
        ["Dash.MonthlyRevenue"] = "Fatturato per Mese",

        // Invoice statuses
        ["Status.Draft"] = "Bozza",
        ["Status.DraftAi"] = "Bozza - Elaborata con AI",
        ["Status.Processing"] = "In Elaborazione",
        ["Status.Completed"] = "Completata",

        // Auth
        ["Auth.LoginTitle"] = "Accedi a NexVoce",
        ["Auth.Username"] = "Nome utente o Email",
        ["Auth.Password"] = "Password",
        ["Auth.SignIn"] = "Accedi",
        ["Auth.InvalidCredentials"] = "Credenziali non valide o utente disabilitato.",
        ["Auth.AccessDenied"] = "Accesso negato",
        ["Auth.AccessDeniedDesc"] = "Non disponi dei permessi necessari per accedere a questa sezione.",
        ["NotFound.Title"] = "Pagina non trovata",
        ["NotFound.Desc"] = "La risorsa richiesta non esiste o è stata spostata.",

        // Onboarding
        ["Onboarding.Title"] = "Configurazione Iniziale NexVoce",
        ["Onboarding.Subtitle"] = "Completa i passaggi guidati per inizializzare il sistema.",
        ["Onboarding.Step0"] = "Database",
        ["Onboarding.Step1"] = "Account Admin",
        ["Onboarding.Step2"] = "Storage",
        ["Onboarding.Step3"] = "Provider AI",
        ["Onboarding.Step4"] = "Mia Azienda",
        ["Onboarding.Step5"] = "Lingua e Tema",

        // Invoices
        ["Invoice.Number"] = "Numero",
        ["Invoice.Client"] = "Cliente",
        ["Invoice.Date"] = "Data",
        ["Invoice.Amount"] = "Importo",
        ["Invoice.OrderNumber"] = "Numero d'ordine",
        ["Invoice.CourtesyCopy"] = "Copia di cortesia (dettaglio righe)",
        ["Invoice.New"] = "Nuova Fattura",
        ["Invoice.Subtotal"] = "Imponibile",
        ["Invoice.Discount"] = "Sconto",
        ["Invoice.Rounding"] = "Arrotondamento (€)",
        ["Invoice.Surcharge"] = "Maggiorazione",
        ["Invoice.Vat"] = "IVA",
        ["Invoice.Total"] = "Totale",
        ["Invoice.Lines"] = "Righe Fattura",
        ["Invoice.AddLine"] = "Aggiungi Riga",
        ["Invoice.SourcePreview"] = "Anteprima Foto Sorgente",

        // AI Pipeline
        ["Ai.Title"] = "Elaborazione AI Agenda",
        ["Ai.UploadFiles"] = "Carica Foto, ZIP o Video",
        ["Ai.StartProcessing"] = "Elabora con AI",
        ["Ai.FfmpegMissing"] = "ffmpeg non rilevato su questo server Linux: l'estrazione da video è disabilitata. Foto e archivi ZIP funzionano normalmente.",
        ["Ai.FfmpegAvailable"] = "ffmpeg disponibile: supporto video attivo",
        ["Ai.JobsHistory"] = "Job di Elaborazione",
        ["Ai.PagesProgress"] = "Pagine / Frame elaborati",
        ["Ai.TakePhoto"] = "Scatta Foto",

        // Flat-Rate Expenses
        ["FlatRate.Title"] = "Spese Forfettarie",
        ["FlatRate.New"] = "Nuovo Riassunto",
        ["FlatRate.Generate"] = "Genera",
        ["FlatRate.Year"] = "Anno",
        ["FlatRate.Client"] = "Cliente",
        ["FlatRate.Version"] = "Versione / Etichetta",
        ["FlatRate.Departure"] = "Località partenza",
        ["FlatRate.RateMode"] = "Modalità Tariffa",
        ["FlatRate.SingleRate"] = "Tariffa unica (€/gg)",
        ["FlatRate.TwoTierRate"] = "2 fasce regionali (€/gg)",
        ["FlatRate.DailyRate"] = "Tariffa giornaliera (€/gg)",
        ["FlatRate.BorderingRate"] = "Tariffa regioni confinanti (€/gg)",
        ["FlatRate.IncludeDrafts"] = "Includi fatture in bozza",
        ["FlatRate.UseAi"] = "Usa arricchimento AI (destinazione, provincia, Gg)",
        ["FlatRate.DuplicateWarning"] = "Esistono già riassunti salvati per questo Cliente e Anno. Puoi comunque creare una nuova versione distinta.",
        ["FlatRate.TotalTrips"] = "Viaggi",
        ["FlatRate.TotalDays"] = "Giorni (Gg)",
        ["FlatRate.TotalDeduction"] = "Totale Deduzione",
        ["FlatRate.ExportExcel"] = "Esporta Excel (.xlsx)",
        ["FlatRate.ExportPdf"] = "Esporta PDF",
        ["FlatRate.AddLine"] = "Aggiungi Viaggio",
        ["FlatRate.Recalculate"] = "Ricalcola Totali",
        ["FlatRate.AllMonths"] = "Tutti i mesi"
    };

    private static readonly Dictionary<string, string> En = new()
    {
        // Nav
        ["Nav.Dashboard"] = "Dashboard",
        ["Nav.Company"] = "My Company",
        ["Nav.Clients"] = "Clients",
        ["Nav.Products"] = "Products & KM",
        ["Nav.Components"] = "Components",
        ["Nav.Invoices"] = "Invoices",
        ["Nav.AiProcessing"] = "AI Processing",
        ["Nav.FlatRateExpenses"] = "Flat-Rate Expenses",
        ["Nav.Settings"] = "Settings",
        ["Nav.Logout"] = "Sign Out",

        // Common
        ["Common.Search"] = "Search invoices, clients, products...",
        ["Common.Save"] = "Save",
        ["Common.Cancel"] = "Cancel",
        ["Common.Delete"] = "Delete",
        ["Common.Edit"] = "Edit",
        ["Common.Add"] = "Add",
        ["Common.New"] = "New",
        ["Common.Close"] = "Close",
        ["Common.Back"] = "Back",
        ["Common.Next"] = "Next",
        ["Common.Finish"] = "Finish",
        ["Common.Actions"] = "Actions",
        ["Common.Status"] = "Status",
        ["Common.Active"] = "Active",
        ["Common.Inactive"] = "Inactive",
        ["Common.Default"] = "Default",
        ["Common.Loading"] = "Loading...",
        ["Common.NoData"] = "No data available",
        ["Common.ConfirmDelete"] = "Confirm deletion?",
        ["Common.SavedSuccess"] = "Saved successfully",
        ["Common.DeletedSuccess"] = "Deleted successfully",
        ["Common.Error"] = "An error occurred",
        ["Common.ReadOnly"] = "Read-only (Viewer)",
        ["Common.Monitor"] = "Monitor",
        ["Common.Refresh"] = "Refresh",
        ["Common.Retry"] = "Retry",
        ["Common.TestConnection"] = "Test Connection",
        ["Common.RequiredField"] = "Required",

        // Dashboard
        ["Dash.Title"] = "NexVoce Dashboard",
        ["Dash.TotalRevenue"] = "Total Revenue",
        ["Dash.DraftInvoices"] = "Draft Invoices",
        ["Dash.ProcessingAi"] = "AI Processing",
        ["Dash.Completed"] = "Completed",
        ["Dash.AiPipeline"] = "AI Processing Pipeline (Background)",
        ["Dash.NoActiveJobs"] = "No active AI jobs right now",
        ["Dash.RecentInvoices"] = "Recent Invoices",
        ["Dash.InvoiceStatuses"] = "Invoice Statuses",
        ["Dash.MonthlyRevenue"] = "Monthly Revenue",

        // Invoice statuses
        ["Status.Draft"] = "Draft",
        ["Status.DraftAi"] = "Draft - AI Processed",
        ["Status.Processing"] = "Processing",
        ["Status.Completed"] = "Completed",

        // Auth
        ["Auth.LoginTitle"] = "Sign in to NexVoce",
        ["Auth.Username"] = "Username or Email",
        ["Auth.Password"] = "Password",
        ["Auth.SignIn"] = "Sign In",
        ["Auth.InvalidCredentials"] = "Invalid credentials or disabled account.",
        ["Auth.AccessDenied"] = "Access Denied",
        ["Auth.AccessDeniedDesc"] = "You do not have permission to access this section.",
        ["NotFound.Title"] = "Not Found",
        ["NotFound.Desc"] = "Sorry, the content you are looking for does not exist.",

        // Onboarding
        ["Onboarding.Title"] = "NexVoce Initial Setup",
        ["Onboarding.Subtitle"] = "Complete the guided steps to initialize the system.",
        ["Onboarding.Step0"] = "Database",
        ["Onboarding.Step1"] = "Admin Account",
        ["Onboarding.Step2"] = "Storage",
        ["Onboarding.Step3"] = "AI Provider",
        ["Onboarding.Step4"] = "My Company",
        ["Onboarding.Step5"] = "Language & Theme",

        // Invoices
        ["Invoice.Number"] = "Number",
        ["Invoice.Client"] = "Client",
        ["Invoice.Date"] = "Date",
        ["Invoice.Amount"] = "Amount",
        ["Invoice.OrderNumber"] = "Order Number",
        ["Invoice.CourtesyCopy"] = "Courtesy copy (detailed lines)",
        ["Invoice.New"] = "New Invoice",
        ["Invoice.Subtotal"] = "Subtotal",
        ["Invoice.Discount"] = "Discount",
        ["Invoice.Rounding"] = "Rounding (€)",
        ["Invoice.Surcharge"] = "Surcharge",
        ["Invoice.Vat"] = "VAT",
        ["Invoice.Total"] = "Total",
        ["Invoice.Lines"] = "Invoice Lines",
        ["Invoice.AddLine"] = "Add Line",
        ["Invoice.SourcePreview"] = "Source Photo Preview",

        // AI Pipeline
        ["Ai.Title"] = "Agenda AI Processing",
        ["Ai.UploadFiles"] = "Upload Photos, ZIP or Video",
        ["Ai.StartProcessing"] = "Process with AI",
        ["Ai.FfmpegMissing"] = "ffmpeg was not found on this Linux server: video extraction is disabled. Photos and ZIP archives work normally.",
        ["Ai.FfmpegAvailable"] = "ffmpeg available: video support enabled",
        ["Ai.JobsHistory"] = "Processing Jobs",
        ["Ai.PagesProgress"] = "Pages / Frames processed",
        ["Ai.TakePhoto"] = "Take Photo",

        // Flat-Rate Expenses
        ["FlatRate.Title"] = "Flat-Rate Expenses",
        ["FlatRate.New"] = "New Summary",
        ["FlatRate.Generate"] = "Generate",
        ["FlatRate.Year"] = "Year",
        ["FlatRate.Client"] = "Client",
        ["FlatRate.Version"] = "Version / Label",
        ["FlatRate.Departure"] = "Departure location",
        ["FlatRate.RateMode"] = "Rate Mode",
        ["FlatRate.SingleRate"] = "Single daily rate (€/day)",
        ["FlatRate.TwoTierRate"] = "2-tier regional rate (€/day)",
        ["FlatRate.DailyRate"] = "Daily rate (€/day)",
        ["FlatRate.BorderingRate"] = "Bordering regions rate (€/day)",
        ["FlatRate.IncludeDrafts"] = "Include draft invoices",
        ["FlatRate.UseAi"] = "Use AI enrichment (destination, province, days)",
        ["FlatRate.DuplicateWarning"] = "One or more summaries already exist for this Client and Year. You can still create a new distinct version.",
        ["FlatRate.TotalTrips"] = "Trips",
        ["FlatRate.TotalDays"] = "Days",
        ["FlatRate.TotalDeduction"] = "Total Deduction",
        ["FlatRate.ExportExcel"] = "Export Excel (.xlsx)",
        ["FlatRate.ExportPdf"] = "Export PDF",
        ["FlatRate.AddLine"] = "Add Trip",
        ["FlatRate.Recalculate"] = "Recalculate Totals",
        ["FlatRate.AllMonths"] = "All months"
    };
}
