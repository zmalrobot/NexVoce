using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using NexVoce.Domain.Contracts;
using NexVoce.Domain.Enums;

namespace NexVoce.Infrastructure.Ai;

public interface IAiProviderClient
{
    Task<AiConnectionTestResult> TestConnectionAsync(AiProviderConfig config, CancellationToken ct = default);
    Task<List<string>> DiscoverStrataModelsAsync(string endpoint, string? apiKey, CancellationToken ct = default);
    Task<AiExtractionResult> AnalyzeAgendaImageAsync(
        AiProviderConfig config,
        byte[] imageBytes,
        string mimeType,
        CancellationToken ct = default);
    Task<string> CompleteJsonAsync(
        AiProviderConfig config,
        string systemPrompt,
        string userPrompt,
        CancellationToken ct = default);
}

public class AiProviderClient(
    IHttpClientFactory httpClientFactory,
    ILogger<AiProviderClient> logger) : IAiProviderClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<AiConnectionTestResult> TestConnectionAsync(AiProviderConfig config, CancellationToken ct = default)
    {
        try
        {
            if (config.ProviderType == AiProviderType.GoogleAi)
            {
                if (string.IsNullOrWhiteSpace(config.GoogleApiKey))
                    return new AiConnectionTestResult(false, "Google AI API Key mancante.");

                var client = httpClientFactory.CreateClient("AiClient");
                var url = $"https://generativelanguage.googleapis.com/v1beta/models?key={Uri.EscapeDataString(config.GoogleApiKey)}";
                using var resp = await client.GetAsync(url, ct);
                if (!resp.IsSuccessStatusCode)
                {
                    var err = await resp.Content.ReadAsStringAsync(ct);
                    return new AiConnectionTestResult(false, $"Errore Google AI ({(int)resp.StatusCode}): {Truncate(err, 220)}");
                }

                var json = await resp.Content.ReadAsStringAsync(ct);
                var models = new List<string>();
                var doc = JsonNode.Parse(json);
                var arr = doc?["models"]?.AsArray();
                if (arr is not null)
                {
                    foreach (var m in arr)
                    {
                        var name = m?["name"]?.GetValue<string>()?.Replace("models/", "");
                        if (!string.IsNullOrWhiteSpace(name) && name.Contains("gemini", StringComparison.OrdinalIgnoreCase))
                            models.Add(name);
                    }
                }

                return new AiConnectionTestResult(true, $"Connessione Google AI riuscita ({models.Count} modelli Gemini disponibili).", models);
            }
            else
            {
                if (string.IsNullOrWhiteSpace(config.StrataEndpoint))
                    return new AiConnectionTestResult(false, "Endpoint Strata mancante.");

                var models = await DiscoverStrataModelsAsync(config.StrataEndpoint, config.StrataApiKey, ct);
                return new AiConnectionTestResult(true, $"Connessione Strata riuscita ({models.Count} modelli rilevati).", models);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "AI connection test failed for {Provider}", config.ProviderType);
            return new AiConnectionTestResult(false, $"Connessione fallita: {ex.Message}");
        }
    }

    public async Task<List<string>> DiscoverStrataModelsAsync(string endpoint, string? apiKey, CancellationToken ct = default)
    {
        var client = httpClientFactory.CreateClient("AiClient");
        var baseUrl = endpoint.TrimEnd('/');
        var url = baseUrl.EndsWith("/models", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : $"{baseUrl}/models";

        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        if (!string.IsNullOrWhiteSpace(apiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        using var resp = await client.SendAsync(req, ct);
        resp.EnsureSuccessStatusCode();

        var body = await resp.Content.ReadAsStringAsync(ct);
        var doc = JsonNode.Parse(body);
        var models = new List<string>();

        var dataArr = doc?["data"]?.AsArray();
        if (dataArr is not null)
        {
            foreach (var item in dataArr)
            {
                var id = item?["id"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(id))
                    models.Add(id);
            }
        }

        return models;
    }

    public async Task<AiExtractionResult> AnalyzeAgendaImageAsync(
        AiProviderConfig config,
        byte[] imageBytes,
        string mimeType,
        CancellationToken ct = default)
    {
        var base64 = Convert.ToBase64String(imageBytes);
        var prompt = string.IsNullOrWhiteSpace(config.CustomExtractionPrompt)
            ? AiProviderConfig.DefaultExtractionPrompt
            : config.CustomExtractionPrompt;

        string rawText;
        if (config.ProviderType == AiProviderType.GoogleAi)
        {
            rawText = await CallGoogleGeminiAsync(config, base64, mimeType, prompt, ct);
        }
        else
        {
            rawText = await CallStrataOpenAiAsync(config, base64, mimeType, prompt, ct);
        }

        return ParseExtractionResponse(rawText);
    }

    public async Task<string> CompleteJsonAsync(
        AiProviderConfig config,
        string systemPrompt,
        string userPrompt,
        CancellationToken ct = default)
    {
        if (config.ProviderType == AiProviderType.GoogleAi)
        {
            return await CallGoogleGeminiTextJsonAsync(config, systemPrompt, userPrompt, ct);
        }

        return await CallStrataOpenAiTextJsonAsync(config, systemPrompt, userPrompt, ct);
    }

    private async Task<string> CallGoogleGeminiTextJsonAsync(
        AiProviderConfig config,
        string systemPrompt,
        string userPrompt,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(config.GoogleApiKey))
            throw new InvalidOperationException("Google AI API Key non configurata.");

        var model = string.IsNullOrWhiteSpace(config.GoogleModel) ? "gemini-2.5-flash" : config.GoogleModel;
        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(config.GoogleApiKey)}";

        var payload = new
        {
            systemInstruction = new
            {
                parts = new[] { new { text = systemPrompt } }
            },
            contents = new[]
            {
                new
                {
                    parts = new[] { new { text = userPrompt } }
                }
            },
            generationConfig = new
            {
                temperature = 0.1,
                responseMimeType = "application/json"
            }
        };

        var client = httpClientFactory.CreateClient("AiClient");
        using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var resp = await client.PostAsync(url, content, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Google AI HTTP {(int)resp.StatusCode}: {Truncate(body, 400)}");

        var doc = JsonNode.Parse(body);
        var text = doc?["candidates"]?[0]?["content"]?["parts"]?[0]?["text"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("Risposta vuota da Google AI.");

        return text;
    }

    private async Task<string> CallStrataOpenAiTextJsonAsync(
        AiProviderConfig config,
        string systemPrompt,
        string userPrompt,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(config.StrataEndpoint))
            throw new InvalidOperationException("Endpoint Strata non configurato.");

        var baseUrl = config.StrataEndpoint.TrimEnd('/');
        var url = baseUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : $"{baseUrl}/chat/completions";

        var payload = new
        {
            model = config.StrataModel,
            temperature = 0.1,
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            }
        };

        var client = httpClientFactory.CreateClient("AiClient");
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrWhiteSpace(config.StrataApiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.StrataApiKey);

        using var resp = await client.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Strata HTTP {(int)resp.StatusCode}: {Truncate(body, 400)}");

        var doc = JsonNode.Parse(body);
        var text = doc?["choices"]?[0]?["message"]?["content"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("Risposta vuota da Strata.");

        return text;
    }

    private async Task<string> CallGoogleGeminiAsync(
        AiProviderConfig config,
        string base64Image,
        string mimeType,
        string prompt,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(config.GoogleApiKey))
            throw new InvalidOperationException("Google AI API Key non configurata.");

        var model = string.IsNullOrWhiteSpace(config.GoogleModel) ? "gemini-2.5-flash" : config.GoogleModel;
        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(config.GoogleApiKey)}";

        var payload = new
        {
            contents = new[]
            {
                new
                {
                    parts = new object[]
                    {
                        new { text = prompt },
                        new
                        {
                            inline_data = new
                            {
                                mime_type = mimeType,
                                data = base64Image
                            }
                        }
                    }
                }
            },
            generationConfig = new
            {
                temperature = 0.1,
                responseMimeType = "application/json"
            }
        };

        var client = httpClientFactory.CreateClient("AiClient");
        using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var resp = await client.PostAsync(url, content, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Google AI HTTP {(int)resp.StatusCode}: {Truncate(body, 400)}");

        var doc = JsonNode.Parse(body);
        var text = doc?["candidates"]?[0]?["content"]?["parts"]?[0]?["text"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("Risposta vuota da Google AI.");

        return text;
    }

    private async Task<string> CallStrataOpenAiAsync(
        AiProviderConfig config,
        string base64Image,
        string mimeType,
        string prompt,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(config.StrataEndpoint))
            throw new InvalidOperationException("Endpoint Strata non configurato.");

        var baseUrl = config.StrataEndpoint.TrimEnd('/');
        var url = baseUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : $"{baseUrl}/chat/completions";

        var dataUri = $"data:{mimeType};base64,{base64Image}";
        var payload = new
        {
            model = config.StrataModel,
            temperature = 0.1,
            messages = new object[]
            {
                new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = prompt },
                        new
                        {
                            type = "image_url",
                            image_url = new { url = dataUri }
                        }
                    }
                }
            }
        };

        var client = httpClientFactory.CreateClient("AiClient");
        using var req = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        if (!string.IsNullOrWhiteSpace(config.StrataApiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.StrataApiKey);

        using var resp = await client.SendAsync(req, ct);
        var body = await resp.Content.ReadAsStringAsync(ct);

        if (!resp.IsSuccessStatusCode)
            throw new HttpRequestException($"Strata HTTP {(int)resp.StatusCode}: {Truncate(body, 400)}");

        var doc = JsonNode.Parse(body);
        var text = doc?["choices"]?[0]?["message"]?["content"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("Risposta vuota da Strata.");

        return text;
    }

    public static AiExtractionResult ParseExtractionResponse(string rawText)
    {
        var jsonText = ExtractJsonBlock(rawText);
        var dto = JsonSerializer.Deserialize<RawAiDto>(jsonText, JsonOptions)
            ?? throw new InvalidOperationException("Impossibile deserializzare il JSON restituito dal modello AI.");

        var classification = dto.Classification?.Trim().ToLowerInvariant() switch
        {
            "trip" or "viaggio" => AiPageClassification.Trip,
            "monthlysummary" or "summary" or "riepilogo" => AiPageClassification.MonthlySummary,
            "mixedtripandsummary" or "mixed" => AiPageClassification.MixedTripAndSummary,
            "ignore" or "nonpertinente" => AiPageClassification.Ignore,
            _ => dto.Trip is not null ? AiPageClassification.Trip : AiPageClassification.Unknown
        };

        return new AiExtractionResult
        {
            Classification = classification,
            Confidence = dto.Confidence ?? 0.85,
            Notes = dto.Notes,
            Trip = dto.Trip,
            MonthlySummary = dto.MonthlySummary,
            RawResponse = rawText
        };
    }

    public static string ExtractJsonBlock(string text)
    {
        var trimmed = text.Trim();

        // Strip reasoning <think>...</think> tags if emitted by local LLMs
        var thinkEnd = trimmed.LastIndexOf("</think>", StringComparison.OrdinalIgnoreCase);
        if (thinkEnd >= 0)
        {
            trimmed = trimmed[(thinkEnd + "</think>".Length)..].Trim();
        }

        if (trimmed.StartsWith("```"))
        {
            var firstBrace = trimmed.IndexOf('{');
            var lastBrace = trimmed.LastIndexOf('}');
            if (firstBrace >= 0 && lastBrace > firstBrace)
                return trimmed[firstBrace..(lastBrace + 1)];
        }
        var start = trimmed.IndexOf('{');
        var end = trimmed.LastIndexOf('}');
        if (start >= 0 && end > start)
            return trimmed[start..(end + 1)];
        return trimmed;
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max] + "...";

    private sealed class RawAiDto
    {
        public string? Classification { get; set; }
        public double? Confidence { get; set; }
        public string? Notes { get; set; }
        public AiTripData? Trip { get; set; }
        public AiMonthlySummaryData? MonthlySummary { get; set; }
    }
}
