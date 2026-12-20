<p align="center">
  <img src="Assets/logo.png" alt="NexVoce Logo" width="96" />
</p>

<h1 align="center">NexVoce</h1>

<p align="center">
  <strong>Modern .NET 11 Blazor invoicing & AI agenda extraction web application for Linux</strong><br />
  Dual DB (SQLite / MySQL) · QuestPDF, ClosedXML &amp; FatturaPA XML · Vision AI Pipeline · Flat-Rate Expenses · Live Camera · SMTP Email
</p>

<p align="center">
  <img src="Assets/themes.jpeg" alt="NexVoce Light & Dark UI Preview" width="820" />
</p>

---

## Panoramica

**NexVoce** è un'applicazione web moderna progettata per sostituire i gestionali di fatturazione legacy con un'interfaccia reattiva (**Blazor Web App — Interactive Server** + **MudBlazor**), un motore di calcolo fiscale deterministico, esportazione **PDF** e **XML FatturaPA**, invio email via **SMTP** e una **pipeline AI in background** in grado di estrarre viaggi, bolle e importi da foto, archivi ZIP, video (`ffmpeg`) o scatti diretti da fotocamera/webcam.

Tutte le date vengono archiviate su database in **UTC** e convertite lato interfaccia nella timezone del cliente.

---

## Funzionalità Principali

### Dashboard & UX
- **Home / Dashboard:** KPI cards (Totale Fatturato, Bozze, In Elaborazione AI, Completate), stato in tempo reale della pipeline AI, tabella delle ultime fatture con azioni rapide (`PDF`, `XML`), grafici di distribuzione stati e fatturato mensile.
- **Temi e Lingue:** Tema **Chiaro** e **Scuro** persistenti, interfaccia multilingua **Italiano (`IT`) / Inglese (`EN`)**, layout completamente responsive (desktop, tablet, smartphone) e **Skeleton loaders** su tutti i caricamenti.

### Autenticazione & Sicurezza (RBAC a 3 Livelli)
- Accesso tramite **Username o Email** con password hashate (PBKDF2) e cookie sicuri.
- **Admin:** accesso completo, gestione utenti/ruoli, impostazioni AI, database, storage ed email SMTP.
- **Editor:** gestione operativa di anagrafiche, prodotti, componenti, fatture ed elaborazioni AI.
- **Viewer:** accesso in sola lettura a dashboard, anagrafiche, fatture e stato elaborazioni.
- Segreti applicativi (API Key AI, password MySQL, password SMTP) cifrati a riposo tramite **ASP.NET Core Data Protection**.

### Anagrafiche & Fatturazione Unificata
- **Mia Azienda:** vista riepilogativa con logo aziendale e modalità modifica dedicata (dati fiscali, `Iscr. Impr. / REA`, regime fiscale, IBAN, modalità di pagamento).
- **Clienti:** anagrafica completa con P.IVA, Codice SDI, PEC, **Email** e **Timezone** di riferimento.
- **Prodotti / Servizi:** catalogo personalizzabile (es. `Km`, `Forfait`, `Consegna`, ecc.) con unità di misura, prezzo predefinito e template descrizione.
- **Componenti Aggiuntivi:** gestione di sconti percentuali/fissi, aliquote IVA, maggiorazioni (es. rincaro gasolio) e arrotondamenti.
- **Editor Fatture Unificato:** stessa UI per fatture manuali e generate da AI, ciclo di vita (`Bozza`, `In elaborazione`, `Completata`), flag `Elaborata con AI`, campo **Data** per singola riga con ordinamento cronologico automatico e calcolo deterministico di subtotale, sconto, maggiorazioni, IVA e totale.

### Export PDF, FatturaPA XML & Invio Email
- **PDF (QuestPDF):** generazione PDF in modalità *Copia di cortesia* (dettaglio righe) o *Aggregata* per articolo, con logo e dati bancari.
- **XML FatturaPA (`FPR12`):** esportazione file XML conforme pronto per il download manuale (senza integrazione diretta SDI/firma digitale).
- **Invio Email (SMTP):** configurabile da Impostazioni (flag on/off, host/porta/STARTTLS/SSL, credenziali cifrate, oggetto e corpo precompilati con placeholder dinamici `{NumeroFattura}`, `{DataFattura}`, `{NomeCliente}`, `{Totale}`, ecc.). Dal dettaglio fattura apre un popup di anteprima con il PDF allegato e, a invio riuscito, marca automaticamente la fattura come **Completata**.

### Pipeline AI in Background & Acquisizione Media
- **Input multi-formato:** caricamento multiplo di immagini (`JPEG`, `PNG`, `WebP`), archivi `ZIP` (con protezione Zip-Slip) e **video** estratti automaticamente in fotogrammi chiave tramite **`ffmpeg`** (con rilevamento automatico della dipendenza e avviso non bloccante se assente).
- **Acquisizione Fotocamera / Webcam (1..N scatti):** cattura diretta dal browser via `getUserMedia` (con preferenza fotocamera posteriore su mobile, switch lente, galleria anteprime, rilascio garantito degli stream media alla chiusura e fallback `capture="environment"` in contesti non HTTPS).
- **Job persistenti su DB:** stato salvato per singolo job e singola pagina/frame (sopravvive ai riavvii), pannello di monitoraggio live, **Retry** sugli elementi falliti, **Termina**, **Kill forzato** ed **Elimina Job**, blocco temporaneo della fattura in elaborazione e notifica toast con link diretto a fine lavoro.
- **Provider AI supportati:**
  - **Google AI API** (Gemini Vision).
  - **Strata / Endpoint OpenAI-compatible locale** (configurazione completa di base URL, API key opzionale, modello Vision, timeout e concorrenza).

### Riassunto Annuale Spese Forfettarie
- **Generazione Ibrida (Codice + AI):** combina query e calcoli matematici deterministici sulle fatture con arricchimento AI (tramite il provider configurato **Google AI API** o **Strata** locale) per estrarre la destinazione principale, la sigla provincia e stimare i giorni di trasferta (`Gg`), con **fallback deterministico non bloccante** in caso di errore/timeout del provider AI.
- **Filtri e Multi-Versione:** filtra di default le sole fatture in stato `Completata` (con toggle opzionale per includere le `Bozze`) e avvisa senza bloccare in presenza di riassunti già esistenti per lo stesso **Anno + Cliente**, consentendo di salvare più versioni distinte.
- **Tariffe Flessibili & Revisione Completa:** supporta sia la **tariffa unica giornaliera** configurabile (anche `0`/vuota in attesa del decreto MEF, con ricalcolo istantaneo) sia la modalità a **2 fasce regionali**, oltre a un editor completo per rivedere, correggere, aggiungere o rimuovere singole righe per mese.
- **Esportazione Excel (`.xlsx`) e PDF:**
  - **Excel (`.xlsx`):** workbook unico con foglio `Riepilogo Annuale` (formule cross-sheet) + 12 fogli mensili (`Gennaio..Dicembre`) in A4 orizzontale con formule `=SUM(...)`.
  - **PDF:** A4 verticale coerente con lo stile grafico del PDF fattura di NexVoce (logo, intestazione aziendale, riepilogo annuale e dettaglio mensile).
- **Coerenza Architetturale:** supporto completo a **RBAC** (`Admin`/`Editor` scrittura, `Viewer` sola lettura + export), **Dual DB (SQLite / MySQL)** inclusa la migrazione guidata (Wipe & Overwrite), date **UTC** convertite nella timezone del cliente, localizzazione **IT / EN**, temi **Chiaro / Scuro** e UI responsive con `MudSkeleton`.

### Dual Database (SQLite & MySQL) con Migrazione
- Supporto nativo **SQLite** (zero configurazione) e **MySQL** tramite EF Core.
- **Testa Connessione** nel Wizard e in Impostazioni.
- **Migrazione guidata (Wipe & Overwrite):** consente all'Admin di cambiare provider/database in qualsiasi momento pulendo il target e copiando integralmente tutti i record con ID, relazioni e date UTC preservati, lasciando intatto il DB sorgente in caso di errore.

---

## Stack Tecnologico

| Livello | Tecnologia |
| :--- | :--- |
| **Runtime & Web** | .NET 11 (`net11.0`), ASP.NET Core Blazor Web App (Interactive Server) |
| **UI & Componenti** | MudBlazor |
| **Persistenza** | Entity Framework Core 11 (`Sqlite` + `MySql.EntityFrameworkCore`) |
| **Export Documenti** | QuestPDF (PDF), ClosedXML (Excel `.xlsx`), `System.Xml.Linq` (FatturaPA `FPR12` XML) |
| **Email** | MailKit (SMTP / STARTTLS / SSL) |
| **Media & Video** | `ffmpeg` (estrazione frame video multithread), WebRTC `getUserMedia` (fotocamera/webcam) |
| **Test** | xUnit (`tests/NexVoce.Tests`) |

---

## Prerequisiti (Linux)

- **.NET 11 SDK** (o Runtime ASP.NET Core 11 per il deploy in produzione)
- **`ffmpeg`** *(opzionale, richiesto solo per l'estrazione frame da file video)*:
  ```bash
  # Debian / Ubuntu
  sudo apt update && sudo apt install -y ffmpeg

  # Fedora / Nobara / RHEL
  sudo dnf install -y ffmpeg
  ```
- **MySQL 8+ / MariaDB** *(opzionale, solo se si sceglie il provider MySQL al posto di SQLite)*

---

## Installazione e Avvio Locale

```bash
# 1. Clona il repository
git clone https://github.com/zmalrobot/NexVoce.git
cd NexVoce

# 2. Compila ed esegui i test
dotnet build NexVoce.slnx
dotnet test NexVoce.slnx

# 3. Avvia l'applicazione
dotnet run --project src/NexVoce.Web
```

L'applicazione sarà raggiungibile all'indirizzo mostrato in console (es. `http://localhost:5000` o `https://localhost:5001`).

### Struttura della Soluzione
```text
NexVoce.slnx
├── Assets/                     # Logo e mockup UI
├── deploy/                     # Template systemd e Nginx per VM Linux
├── src/
│   ├── NexVoce.Domain/         # Entità, enum, calcolatore fiscale, normalizzatore, contratti
│   ├── NexVoce.Infrastructure/ # EF Core (SQLite/MySQL), migrazione DB, AI, ffmpeg, PDF/XML, SMTP
│   └── NexVoce.Web/            # Blazor Interactive Server, pagine MudBlazor, auth, JS interop
└── tests/
    └── NexVoce.Tests/          # Suite di test xUnit (calcoli, export, AI pipeline, DB, email)
```

---

## Primo Avvio (Onboarding Wizard)

Quando il database non è ancora inizializzato, NexVoce avvia automaticamente l'**Onboarding Wizard**:

1. **Database:** scegli tra **SQLite** (percorso locale) o **MySQL** (host, porta, DB, utente, password) e verifica con **Testa Connessione**.
2. **Account Admin:** imposta username, email e password dell'amministratore iniziale.
3. **Mia Azienda:** inserisci denominazione, P.IVA, Codice Fiscale, indirizzo e dati bancari.
4. **Storage:** conferma o personalizza le directory per upload, elaborazioni ed export.
5. **Provider AI:** configura **Google AI API** (API key + modello Vision) oppure un endpoint **Strata / OpenAI-compatible** (URL, modello, API key opzionale, concorrenza).
6. **Lingua e Tema:** scegli `IT / EN` e `Chiaro / Scuro`.

Tutte le impostazioni configurate nel Wizard (incluse valute, utenti/ruoli, SMTP e cambio/migrazione database) sono modificabili in qualsiasi momento dalla sezione **Impostazioni** (riservata al ruolo `Admin`).

---

## Guida al Deploy su VM Linux

La cartella [`deploy/`](deploy/) include i file pronti per un deploy in produzione dietro **Nginx** e **systemd** (ottimizzati anche per VM a bassa RAM come GCP `e2-micro` da 1 GB).

### 1. Pubblicazione release
```bash
dotnet publish src/NexVoce.Web/NexVoce.Web.csproj -c Release -o /opt/nexvoce
```

### 2. Directory dati e utente di servizio
```bash
sudo useradd --system --no-create-home --shell /usr/sbin/nologin nexvoce
sudo mkdir -p /var/lib/nexvoce/keys
sudo chown -R nexvoce:nexvoce /opt/nexvoce /var/lib/nexvoce
```

### 3. Servizio `systemd`
Copia [`deploy/nexvoce.service`](deploy/nexvoce.service) in `/etc/systemd/system/nexvoce.service`, adatta eventuali variabili d'ambiente (`ASPNETCORE_URLS`, percorsi `/var/lib/nexvoce/*`) e abilitalo:
```bash
sudo cp deploy/nexvoce.service /etc/systemd/system/nexvoce.service
sudo systemctl daemon-reload
sudo systemctl enable --now nexvoce
sudo systemctl status nexvoce
```

### 4. Reverse Proxy Nginx + HTTPS (Certbot)
Copia [`deploy/nginx-nexvoce.conf`](deploy/nginx-nexvoce.conf) in `/etc/nginx/sites-available/nexvoce`, sostituisci `nexvoce.example.com` con il tuo dominio e abilita il sito:
```bash
sudo cp deploy/nginx-nexvoce.conf /etc/nginx/sites-available/nexvoce
sudo ln -s /etc/nginx/sites-available/nexvoce /etc/nginx/sites-enabled/nexvoce
sudo nginx -t && sudo systemctl reload nginx
```

> **Nota importante su HTTPS e Fotocamera/Webcam:**
> I browser moderni consentono l'accesso alla fotocamera live (`navigator.mediaDevices.getUserMedia`) **esclusivamente su `localhost` o su origini HTTPS**. Per utilizzare lo scatto multiplo live da smartphone o PC in produzione, abilita un certificato TLS con Let's Encrypt:
> ```bash
> sudo certbot --nginx -d tuo-dominio.example.com
> ```
> In assenza di HTTPS, NexVoce mostra un avviso non bloccante e rende comunque disponibile il fallback tramite fotocamera nativa/caricamento file.

---

## Licenza

Distribuito sotto licenza **MIT**.
