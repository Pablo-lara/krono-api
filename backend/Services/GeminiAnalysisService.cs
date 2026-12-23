using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Krono.Api.Models;

namespace Krono.Api.Services;

public sealed class GeminiAnalysisService(
    HttpClient httpClient,
    IConfiguration configuration,
    ILogger<GeminiAnalysisService> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly int[] RetryDelaysMs = [600, 1500, 3000];

    public async Task<AnaliseCurriculoResponse> AnalyzeAsync(
        string resumeText,
        string jobDescription,
        CancellationToken cancellationToken = default)
    {
        var apiKey = configuration["Gemini:ApiKey"]
            ?? throw new InvalidOperationException("Chave Gemini:ApiKey não configurada no User Secrets.");

        var primaryModel = configuration["Gemini:Model"] ?? "gemini-2.5-flash-lite";
        var fallbackModel = configuration["Gemini:FallbackModel"];

        var models = BuildModelChain(primaryModel, fallbackModel);

        var systemPrompt = """
            Você é um especialista sênior em recrutamento técnico, redação de currículos e triagem ATS.
            Compare o CURRÍCULO do candidato com a DESCRIÇÃO DA VAGA e retorne:
            1. Diagnóstico objetivo de aderência ATS com pontuação consistente.
            2. Uma versão reescrita e bem estruturada do currículo (curriculoReescrito), pronta para PDF e envio.

            Regras obrigatórias de fidelidade e ATS:
            - Baseie-se EXCLUSIVAMENTE nos fatos presentes no currículo original e na descrição da vaga. Nunca invente empresas, cargos, datas, cursos, certificações ou métricas.
            - Preserve evidências e detalhes técnicos relevantes ao reescrever: não resuma experiências ou projetos a ponto de apagar stacks, arquiteturas ou responsabilidades já comprovadas.
            - Quando o currículo comprovar uma competência exigida pela vaga, use a nomenclatura exata da vaga/stack (ex.: ASP.NET Core, T-SQL, CI/CD, Azure) em vez de sinonimizar.
            - Separe SEMPRE palavras, cargos, datas, tecnologias e frases que vieram grudadas na extração do PDF original.
            - Escreva em português natural, direto e humano (evite clichês inflados ou tom robótico).
            - Em experiências e projetos, use bullets concisos iniciados por verbo de ação no passado (ex.: "Desenvolvi...", "Implementei...", "Estruturei...").
            - Em habilidades, agrupe por categoria (ex.: Back-end, Front-end, Bancos de Dados, Ferramentas).

            Rubrica obrigatória para scoreAderencia (0 a 100):
            - 85-100: Forte aderência comprovada à maioria dos requisitos obrigatórios e stack principal.
            - 70-84: Bom alinhamento com a stack/base, mas com lacunas pontuais relevantes.
            - 40-69: Aderência parcial; várias exigências da vaga não têm evidência clara no currículo.
            - 0-39: Baixa aderência ou desalinhamento de senioridade/domínio.
            - Avalie o mérito técnico real do currículo, não penalize apenas por formatação limpa de PDF, e explique no resumoDiagnostico os principais fatores que elevaram ou limitaram a nota.
            - Responda estritamente no JSON exigido pelo esquema.
            """;

        var userPrompt = $"""
            === CURRÍCULO ORIGINAL ===
            {resumeText}

            === DESCRIÇÃO DA VAGA ===
            {jobDescription}
            """;

        var payload = new
        {
            system_instruction = new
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
                temperature = 0.15,
                responseMimeType = "application/json",
                responseSchema = new
                {
                    type = "OBJECT",
                    properties = new
                    {
                        scoreAderencia = new { type = "INTEGER" },
                        resumoDiagnostico = new { type = "STRING" },
                        palavrasChavePresentes = new { type = "ARRAY", items = new { type = "STRING" } },
                        palavrasChaveFaltantes = new { type = "ARRAY", items = new { type = "STRING" } },
                        pontosFortes = new { type = "ARRAY", items = new { type = "STRING" } },
                        lacunasCriticas = new { type = "ARRAY", items = new { type = "STRING" } },
                        sugestoesReescrita = new
                        {
                            type = "ARRAY",
                            items = new
                            {
                                type = "OBJECT",
                                properties = new
                                {
                                    secao = new { type = "STRING" },
                                    trechoOriginal = new { type = "STRING" },
                                    trechoSugerido = new { type = "STRING" },
                                    motivo = new { type = "STRING" }
                                },
                                required = new[] { "secao", "trechoOriginal", "trechoSugerido", "motivo" }
                            }
                        },
                        curriculoReescrito = new
                        {
                            type = "OBJECT",
                            properties = new
                            {
                                nomeCompleto = new { type = "STRING" },
                                tituloProfissional = new { type = "STRING" },
                                contato = new { type = "STRING" },
                                resumoProfissional = new { type = "STRING" },
                                experiencias = new
                                {
                                    type = "ARRAY",
                                    items = new
                                    {
                                        type = "OBJECT",
                                        properties = new
                                        {
                                            cargo = new { type = "STRING" },
                                            empresa = new { type = "STRING" },
                                            periodo = new { type = "STRING" },
                                            bullets = new { type = "ARRAY", items = new { type = "STRING" } }
                                        },
                                        required = new[] { "cargo", "empresa", "periodo", "bullets" }
                                    }
                                },
                                projetos = new
                                {
                                    type = "ARRAY",
                                    items = new
                                    {
                                        type = "OBJECT",
                                        properties = new
                                        {
                                            nome = new { type = "STRING" },
                                            stack = new { type = "STRING" },
                                            descricao = new { type = "STRING" },
                                            bullets = new { type = "ARRAY", items = new { type = "STRING" } }
                                        },
                                        required = new[] { "nome", "stack", "bullets" }
                                    }
                                },
                                habilidades = new
                                {
                                    type = "ARRAY",
                                    items = new
                                    {
                                        type = "OBJECT",
                                        properties = new
                                        {
                                            categoria = new { type = "STRING" },
                                            itens = new { type = "ARRAY", items = new { type = "STRING" } }
                                        },
                                        required = new[] { "categoria", "itens" }
                                    }
                                },
                                formacao = new { type = "ARRAY", items = new { type = "STRING" } },
                                idiomas = new { type = "ARRAY", items = new { type = "STRING" } }
                            },
                            required = new[]
                            {
                                "nomeCompleto",
                                "tituloProfissional",
                                "contato",
                                "resumoProfissional",
                                "experiencias",
                                "habilidades",
                                "formacao"
                            }
                        }
                    },
                    required = new[]
                    {
                        "scoreAderencia",
                        "resumoDiagnostico",
                        "palavrasChavePresentes",
                        "palavrasChaveFaltantes",
                        "pontosFortes",
                        "lacunasCriticas",
                        "sugestoesReescrita",
                        "curriculoReescrito"
                    }
                }
            }
        };

        var jsonPayload = JsonSerializer.Serialize(payload);
        var responseBody = await SendWithRetryAndFallbackAsync(models, apiKey, jsonPayload, cancellationToken);

        var modelJsonText = ExtractModelJsonText(responseBody);

        return JsonSerializer.Deserialize<AnaliseCurriculoResponse>(modelJsonText, JsonOptions)
            ?? throw new InvalidOperationException("Não foi possível desserializar o JSON retornado pelo Gemini.");
    }

    private async Task<string> SendWithRetryAndFallbackAsync(
        IReadOnlyList<string> models,
        string apiKey,
        string jsonPayload,
        CancellationToken cancellationToken)
    {
        HttpRequestException? lastException = null;

        for (var m = 0; m < models.Count; m++)
        {
            var model = models[m];
            var url = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={apiKey}";

            for (var attempt = 0; attempt <= RetryDelaysMs.Length; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                using var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");
                using var response = await httpClient.PostAsync(url, content, cancellationToken);
                var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

                if (response.IsSuccessStatusCode)
                    return responseBody;

                var statusCode = (int)response.StatusCode;
                var errorMessage = $"Erro na API do Gemini ({statusCode}): {responseBody}";
                var ex = new HttpRequestException(errorMessage, null, response.StatusCode);

                if (!IsTransientStatusCode(statusCode) && !responseBody.Contains("UNAVAILABLE", StringComparison.OrdinalIgnoreCase))
                    throw ex;

                lastException = ex;

                if (attempt < RetryDelaysMs.Length)
                {
                    var jitterMs = Random.Shared.Next(0, 250);
                    var delayMs = RetryDelaysMs[attempt] + jitterMs;

                    logger.LogWarning(
                        "Gemini retornou {StatusCode} no modelo {Model}. Tentativa {Attempt}/{Max} em {DelayMs}ms.",
                        statusCode,
                        model,
                        attempt + 1,
                        RetryDelaysMs.Length + 1,
                        delayMs);

                    await Task.Delay(delayMs, cancellationToken);
                }
            }

            if (m < models.Count - 1)
            {
                logger.LogWarning(
                    "Modelo {Model} esgotou tentativas; alternando para fallback {FallbackModel}.",
                    model,
                    models[m + 1]);
            }
        }

        throw lastException ?? new HttpRequestException("Falha temporária na API do Gemini.");
    }

    private static List<string> BuildModelChain(string primaryModel, string? fallbackModel)
    {
        var chain = new List<string> { primaryModel.Trim() };

        if (!string.IsNullOrWhiteSpace(fallbackModel))
        {
            var normalizedFallback = fallbackModel.Trim();
            if (!string.Equals(chain[0], normalizedFallback, StringComparison.OrdinalIgnoreCase))
                chain.Add(normalizedFallback);
        }

        return chain;
    }

    private static bool IsTransientStatusCode(int statusCode) =>
        statusCode is 408 or 429 or 500 or 502 or 503 or 504;

    private static string ExtractModelJsonText(string responseBody)
    {
        using var doc = JsonDocument.Parse(responseBody);
        var candidates = doc.RootElement.GetProperty("candidates");

        if (candidates.GetArrayLength() == 0)
            throw new InvalidOperationException("O Gemini não retornou candidatos na resposta.");

        var parts = candidates[0]
            .GetProperty("content")
            .GetProperty("parts");

        string? rawText = null;
        foreach (var part in parts.EnumerateArray())
        {
            if (part.TryGetProperty("text", out var textProp))
            {
                var candidateText = textProp.GetString();
                if (!string.IsNullOrWhiteSpace(candidateText))
                {
                    rawText = candidateText;
                    break;
                }
            }
        }

        if (string.IsNullOrWhiteSpace(rawText))
            throw new InvalidOperationException("O Gemini retornou uma resposta vazia.");

        var trimmed = rawText.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewLine = trimmed.IndexOf('\n');
            if (firstNewLine >= 0)
                trimmed = trimmed[(firstNewLine + 1)..];

            var lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
            if (lastFence >= 0)
                trimmed = trimmed[..lastFence];
        }

        return trimmed.Trim();
    }
}