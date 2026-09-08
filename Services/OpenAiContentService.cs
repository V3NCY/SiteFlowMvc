using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace SiteFlow.Services;

public class OpenAiContentService : IAiContentService
{
    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly ILogger<OpenAiContentService> _logger;

    public OpenAiContentService(HttpClient httpClient, IConfiguration configuration, ILogger<OpenAiContentService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
        _apiKey = configuration["OPENAI_API_KEY"]?.Trim() ?? string.Empty;
        ModelName = configuration["AiContent:Model"]?.Trim() ?? "gpt-5.4-mini";
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_apiKey);
    public string ModelName { get; }

    public async Task<IReadOnlyList<AiContentVariant>> GenerateVariantsAsync(AiContentRequest request, CancellationToken cancellationToken = default)
    {
        if (!IsConfigured)
            throw new InvalidOperationException("OPENAI_API_KEY не е конфигуриран.");

        var payload = new
        {
            model = ModelName,
            store = false,
            max_output_tokens = 3500,
            reasoning = new { effort = "low" },
            instructions = """
                Вие сте Боби, професионален AI редактор за сайтове на български училища, детски градини,
                университети и обществени институции. Създавайте точен, естествен и граматически правилен
                български текст. Не измисляйте дати, адреси, имена, телефони или факти, които не са подадени.
                При липсваща конкретика използвайте ясни маркери в квадратни скоби. Връщайте точно три
                осезаемо различни варианта: официален, приятелски и кратък. bodyHtml трябва да съдържа само
                семантични HTML елементи section, h2, h3, p, strong, ul, ol и li, без script, style, iframe,
                форми, inline CSS или event атрибути. Всеки вариант трябва да е готов за човешка редакция.
                """,
            input = $"""
                Вид съдържание: {request.ContentType}
                Институция: {request.InstitutionName}
                Вид институция: {request.InstitutionType}
                Тема: {request.Topic}
                Аудитория: {request.Audience}
                Предпочитан тон: {request.Tone}

                Подгответе три различни предложения. За събитие включете места за дата, час и място само
                когато не са предоставени. За страница създайте ясна структура със секции. За новина
                започнете с най-важното и завършете с подходящ следващ ход за читателя.
                """,
            text = new
            {
                format = new
                {
                    type = "json_schema",
                    name = "siteflow_content_variants",
                    strict = true,
                    schema = new
                    {
                        type = "object",
                        properties = new
                        {
                            variants = new
                            {
                                type = "array",
                                minItems = 3,
                                maxItems = 3,
                                items = new
                                {
                                    type = "object",
                                    properties = new
                                    {
                                        label = new { type = "string" },
                                        title = new { type = "string" },
                                        summary = new { type = "string" },
                                        bodyHtml = new { type = "string" }
                                    },
                                    required = new[] { "label", "title", "summary", "bodyHtml" },
                                    additionalProperties = false
                                }
                            }
                        },
                        required = new[] { "variants" },
                        additionalProperties = false
                    }
                },
                verbosity = "medium"
            }
        };

        using var message = new HttpRequestMessage(HttpMethod.Post, "responses");
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
        message.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        using var response = await _httpClient.SendAsync(message, cancellationToken);
        var responseJson = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning("OpenAI content generation failed with status {StatusCode}: {Response}", response.StatusCode, TrimLog(responseJson));
            if ((int)response.StatusCode == 429 && responseJson.Contains("insufficient_quota", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("OpenAI API профилът няма наличен кредит. След зареждане на API баланса Боби ще започне да генерира веднага.");
            if ((int)response.StatusCode == 401)
                throw new InvalidOperationException("OpenAI API ключът не е валиден. Системният администратор трябва да обнови OPENAI_API_KEY.");
            throw new InvalidOperationException($"AI услугата върна грешка ({(int)response.StatusCode}).");
        }

        using var document = JsonDocument.Parse(responseJson);
        var outputText = ExtractOutputText(document.RootElement);
        if (string.IsNullOrWhiteSpace(outputText))
            throw new InvalidOperationException("AI услугата не върна съдържание.");
        using var content = JsonDocument.Parse(outputText);
        if (!content.RootElement.TryGetProperty("variants", out var variantsElement))
            throw new InvalidOperationException("AI отговорът няма очакваните варианти.");

        return variantsElement.EnumerateArray().Take(3).Select(item => new AiContentVariant(
            item.GetProperty("label").GetString() ?? "Вариант",
            item.GetProperty("title").GetString() ?? string.Empty,
            item.GetProperty("summary").GetString() ?? string.Empty,
            item.GetProperty("bodyHtml").GetString() ?? string.Empty)).ToList();
    }

    private static string ExtractOutputText(JsonElement root)
    {
        if (!root.TryGetProperty("output", out var output)) return string.Empty;
        foreach (var item in output.EnumerateArray())
        {
            if (!item.TryGetProperty("content", out var content)) continue;
            foreach (var part in content.EnumerateArray())
            {
                if (part.TryGetProperty("type", out var type) &&
                    type.GetString() == "output_text" &&
                    part.TryGetProperty("text", out var text))
                    return text.GetString() ?? string.Empty;
            }
        }
        return string.Empty;
    }

    private static string TrimLog(string value) => value.Length <= 1000 ? value : value[..1000];
}
