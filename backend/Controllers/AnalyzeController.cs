using System.Security.Claims;
using Krono.Api.Models;
using Krono.Api.Services;
using Microsoft.AspNetCore.Mvc;

namespace Krono.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class AnalyzeController(
    PdfExtractorService pdfExtractor,
    GeminiAnalysisService geminiService,
    AnalysisStore analysisStore,
    ILogger<AnalyzeController> logger) : ControllerBase
{
    private const long MaxPdfSizeBytes = 5 * 1024 * 1024; // 5 MB

    [HttpPost]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(AnaliseCurriculoResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Analyze(
        [FromForm] IFormFile? resume,
        [FromForm] string? jobDescription,
        CancellationToken cancellationToken)
    {
        if (resume is null || resume.Length == 0)
            return BadRequest(new { error = "Envie um arquivo PDF de currículo válido." });

        if (resume.Length > MaxPdfSizeBytes)
            return BadRequest(new { error = "O arquivo PDF deve ter no máximo 5 MB." });

        if (!resume.FileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Apenas arquivos no formato .pdf são aceitos." });

        var trimmedJob = jobDescription?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedJob) || trimmedJob.Length < 30)
            return BadRequest(new { error = "Cole uma descrição de vaga mais completa (mínimo de 30 caracteres)." });

        string resumeText;
        try
        {
            await using var stream = resume.OpenReadStream();
            resumeText = pdfExtractor.ExtractText(stream);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falha ao extrair texto do PDF {FileName}.", resume.FileName);
            return BadRequest(new { error = "Não foi possível ler o PDF enviado. Verifique se ele não está corrompido ou protegido." });
        }

        if (string.IsNullOrWhiteSpace(resumeText))
            return BadRequest(new { error = "Não foi possível extrair texto do PDF. Verifique se ele não é apenas uma imagem escaneada." });

        try
        {
            var result = await geminiService.AnalyzeAsync(resumeText, trimmedJob, cancellationToken);

            var ownerUserId = User?.FindFirstValue(ClaimTypes.NameIdentifier)
                              ?? User?.FindFirstValue("sub")
                              ?? Request.Headers["X-User-Id"].FirstOrDefault();

            var session = analysisStore.Create(resumeText, trimmedJob, result, ownerUserId);

            return Ok(new
            {
                analysisId = session.Id,
                id = session.Id,
                scoreAderencia = result.ScoreAderencia,
                atsScore = result.ScoreAderencia,
                resumoDiagnostico = result.ResumoDiagnostico,
                summaryPreview = result.ResumoDiagnostico,
                palavrasChavePresentes = result.PalavrasChavePresentes,
                matchedKeywords = result.PalavrasChavePresentes,
                palavrasChaveFaltantes = result.PalavrasChaveFaltantes,
                missingKeywords = result.PalavrasChaveFaltantes,
                pontosFortes = result.PontosFortes,
                lacunasCriticas = result.LacunasCriticas,
                risks = result.LacunasCriticas,
                sugestoesReescrita = result.SugestoesReescrita,
                rewrittenBullets = result.SugestoesReescrita
                    .Select(s => $"{s.Secao}: {s.TrechoSugerido}")
                    .ToArray()
            });
        }
        catch (HttpRequestException ex) when (IsTransientGeminiFailure(ex))
        {
            logger.LogWarning(ex, "Gemini indisponível durante POST /api/analyze para {FileName}.", resume.FileName);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                error = "O serviço de análise por IA está com alta demanda no momento. Tente novamente em alguns segundos."
            });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Erro inesperado ao analisar o currículo {FileName}.", resume.FileName);
            return StatusCode(StatusCodes.Status500InternalServerError, new
            {
                error = "Erro interno ao analisar o currículo."
            });
        }
    }

    private static bool IsTransientGeminiFailure(HttpRequestException ex) =>
        ex.Message.Contains("(503)", StringComparison.Ordinal) ||
        ex.Message.Contains("(429)", StringComparison.Ordinal) ||
        ex.Message.Contains("UNAVAILABLE", StringComparison.OrdinalIgnoreCase);
}