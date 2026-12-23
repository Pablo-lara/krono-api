using System.Text.RegularExpressions;
using Krono.Api.Models;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Krono.Api.Services;

public sealed class ResumePdfService
{
    private static readonly string[] KnownSectionHeaders =
    [
        "RESUMO PROFISSIONAL",
        "OBJETIVO",
        "EXPERIÊNCIA PROFISSIONAL",
        "EXPERIENCIA PROFISSIONAL",
        "PROJETOS DESTACADOS",
        "PROJETOS",
        "HABILIDADES TÉCNICAS",
        "HABILIDADES TECNICAS",
        "COMPETÊNCIAS",
        "FORMAÇÃO ACADÊMICA",
        "FORMACAO ACADEMICA",
        "EDUCAÇÃO",
        "IDIOMAS",
        "CERTIFICAÇÕES",
        "CURSOS"
    ];

    public byte[] Generate(AnalysisSession session, string userEmail)
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var rewritten = session.Analysis?.CurriculoReescrito;
        var parsed = rewritten is not null
            ? MapFromRewrittenDto(rewritten, userEmail)
            : ParseResumeText(
                string.IsNullOrWhiteSpace(session.ResumeText) ? string.Empty : session.ResumeText.Trim(),
                userEmail);

        return Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.MarginHorizontal(42);
                page.MarginVertical(36);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(x => x
                    .FontFamily("Lato")
                    .FontSize(10)
                    .FontColor(Colors.Black)
                    .LineHeight(1.35f));

                page.Content().Column(col =>
                {
                    col.Spacing(11);

                    // Cabeçalho limpo do candidato (sem branding do Krono)
                    col.Item().Column(header =>
                    {
                        header.Item().Text(parsed.FullName)
                            .FontSize(18)
                            .Bold()
                            .FontColor(Colors.Black);

                        if (!string.IsNullOrWhiteSpace(parsed.Headline))
                        {
                            header.Item().PaddingTop(2).Text(parsed.Headline)
                                .FontSize(10.5f)
                                .SemiBold()
                                .FontColor(Colors.Grey.Darken3);
                        }

                        if (!string.IsNullOrWhiteSpace(parsed.ContactLine))
                        {
                            header.Item().PaddingTop(3).Text(parsed.ContactLine)
                                .FontSize(9)
                                .FontColor(Colors.Grey.Darken2);
                        }

                        header.Item().PaddingTop(6).LineHorizontal(1).LineColor(Colors.Black);
                    });

                    // Seções estruturadas
                    foreach (var section in parsed.Sections)
                    {
                        if (section.Blocks.Count == 0)
                            continue;

                        col.Item().PaddingTop(3).Column(secCol =>
                        {
                            secCol.Spacing(4);

                            secCol.Item().Text(section.Title)
                                .FontSize(11)
                                .Bold()
                                .FontColor(Colors.Black);

                            secCol.Item().LineHorizontal(0.6f).LineColor(Colors.Grey.Medium);

                            foreach (var block in section.Blocks)
                            {
                                var text = block.Text.Trim();
                                if (string.IsNullOrWhiteSpace(text))
                                    continue;

                                switch (block.Kind)
                                {
                                    case BlockKind.Bullet:
                                        secCol.Item().PaddingLeft(6).Row(row =>
                                        {
                                            row.ConstantItem(10).Text("•").FontSize(10).Bold();
                                            row.RelativeItem().Text(text).FontSize(9.5f);
                                        });
                                        break;

                                    case BlockKind.Subheading:
                                        secCol.Item().PaddingTop(4).Text(text)
                                            .FontSize(10)
                                            .Bold()
                                            .FontColor(Colors.Black);
                                        break;

                                    case BlockKind.Meta:
                                        secCol.Item().Text(text)
                                            .FontSize(9)
                                            .FontColor(Colors.Grey.Darken2);
                                        break;

                                    default:
                                        secCol.Item().Text(text).FontSize(9.5f);
                                        break;
                                }
                            }
                        });
                    }
                });
            });
        }).GeneratePdf();
    }

    private static ParsedResume MapFromRewrittenDto(CurriculoReescritoDto dto, string fallbackEmail)
    {
        var fullName = string.IsNullOrWhiteSpace(dto.NomeCompleto) ? "Currículo" : dto.NomeCompleto.Trim();
        var headline = dto.TituloProfissional?.Trim() ?? string.Empty;
        var contact = string.IsNullOrWhiteSpace(dto.Contato)
            ? (string.IsNullOrWhiteSpace(fallbackEmail) ? string.Empty : $"Email: {fallbackEmail}")
            : dto.Contato.Trim();

        var sections = new List<ResumeSection>();

        if (!string.IsNullOrWhiteSpace(dto.ResumoProfissional))
        {
            var resumoSec = new ResumeSection("RESUMO PROFISSIONAL");
            resumoSec.Blocks.Add(new ResumeBlock(BlockKind.Paragraph, dto.ResumoProfissional.Trim()));
            sections.Add(resumoSec);
        }

        if (dto.Experiencias is { Count: > 0 })
        {
            var expSec = new ResumeSection("EXPERIÊNCIA PROFISSIONAL");
            foreach (var exp in dto.Experiencias)
            {
                var roleCompany = string.Join(" — ",
                    new[] { exp.Cargo?.Trim(), exp.Empresa?.Trim() }
                        .Where(s => !string.IsNullOrWhiteSpace(s)));

                if (!string.IsNullOrWhiteSpace(roleCompany))
                    expSec.Blocks.Add(new ResumeBlock(BlockKind.Subheading, roleCompany));

                if (!string.IsNullOrWhiteSpace(exp.Periodo))
                    expSec.Blocks.Add(new ResumeBlock(BlockKind.Meta, exp.Periodo.Trim()));

                foreach (var bullet in exp.Bullets ?? [])
                {
                    if (!string.IsNullOrWhiteSpace(bullet))
                        expSec.Blocks.Add(new ResumeBlock(BlockKind.Bullet, bullet.Trim().TrimStart('•', '-', '*', '–').Trim()));
                }
            }
            sections.Add(expSec);
        }

        if (dto.Projetos is { Count: > 0 })
        {
            var projSec = new ResumeSection("PROJETOS DESTACADOS");
            foreach (var proj in dto.Projetos)
            {
                if (!string.IsNullOrWhiteSpace(proj.Nome))
                    projSec.Blocks.Add(new ResumeBlock(BlockKind.Subheading, proj.Nome.Trim()));

                var metaParts = new[] { proj.Stack?.Trim(), proj.Descricao?.Trim() }
                    .Where(s => !string.IsNullOrWhiteSpace(s));
                var meta = string.Join(" · ", metaParts);
                if (!string.IsNullOrWhiteSpace(meta))
                    projSec.Blocks.Add(new ResumeBlock(BlockKind.Meta, meta));

                foreach (var bullet in proj.Bullets ?? [])
                {
                    if (!string.IsNullOrWhiteSpace(bullet))
                        projSec.Blocks.Add(new ResumeBlock(BlockKind.Bullet, bullet.Trim().TrimStart('•', '-', '*', '–').Trim()));
                }
            }
            sections.Add(projSec);
        }

        if (dto.Habilidades is { Count: > 0 })
        {
            var skillSec = new ResumeSection("HABILIDADES TÉCNICAS");
            foreach (var hab in dto.Habilidades)
            {
                var items = string.Join(", ", (hab.Itens ?? []).Where(i => !string.IsNullOrWhiteSpace(i)).Select(i => i.Trim()));
                if (string.IsNullOrWhiteSpace(items))
                    continue;

                var line = string.IsNullOrWhiteSpace(hab.Categoria)
                    ? items
                    : $"{hab.Categoria.Trim()}: {items}";
                skillSec.Blocks.Add(new ResumeBlock(BlockKind.Paragraph, line));
            }
            sections.Add(skillSec);
        }

        if (dto.Formacao is { Count: > 0 })
        {
            var eduSec = new ResumeSection("FORMAÇÃO ACADÊMICA");
            foreach (var item in dto.Formacao)
            {
                if (!string.IsNullOrWhiteSpace(item))
                    eduSec.Blocks.Add(new ResumeBlock(BlockKind.Bullet, item.Trim().TrimStart('•', '-', '*', '–').Trim()));
            }
            sections.Add(eduSec);
        }

        if (dto.Idiomas is { Count: > 0 })
        {
            var langSec = new ResumeSection("IDIOMAS");
            foreach (var item in dto.Idiomas)
            {
                if (!string.IsNullOrWhiteSpace(item))
                    langSec.Blocks.Add(new ResumeBlock(BlockKind.Bullet, item.Trim().TrimStart('•', '-', '*', '–').Trim()));
            }
            sections.Add(langSec);
        }

        return new ParsedResume(fullName, headline, contact, sections);
    }

    private static ParsedResume ParseResumeText(string rawText, string fallbackEmail)
    {
        var normalized = rawText.Replace("\r\n", "\n").Replace("\r", "\n");
        normalized = Regex.Replace(normalized, @"[ \t]{2,}", " ");

        foreach (var header in KnownSectionHeaders)
        {
            normalized = Regex.Replace(
                normalized,
                $@"(?<!\n)\s*({Regex.Escape(header)})\s*",
                "\n$1\n",
                RegexOptions.IgnoreCase);
        }

        normalized = Regex.Replace(normalized, @"\.\s*\.", ".");
        normalized = Regex.Replace(
            normalized,
            @"\.\s+(?=(Desenvolvi|Criei|Implementei|Modelei|Otimizei|Gerenciei|Apoiei|Atuei|Colaborei|Reduzi|Aumentei|Integrei|Configurei|Escrevi)\b)",
            ".\n• ");

        var lines = normalized
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        var fullName = lines.Count > 0 ? lines[0] : "Currículo";
        var headline = string.Empty;
        var contactLine = string.IsNullOrWhiteSpace(fallbackEmail) ? string.Empty : $"Email: {fallbackEmail}";
        var startIndex = 1;

        if (lines.Count > 1 && !IsSectionHeader(lines[1]))
        {
            if (lines[1].Contains('@') || lines[1].Contains("LinkedIn", StringComparison.OrdinalIgnoreCase) || lines[1].Contains("GitHub", StringComparison.OrdinalIgnoreCase))
            {
                contactLine = lines[1];
                startIndex = 2;
            }
            else
            {
                headline = lines[1];
                startIndex = 2;
                if (lines.Count > 2 && !IsSectionHeader(lines[2]) &&
                    (lines[2].Contains('@') || lines[2].Contains("LinkedIn", StringComparison.OrdinalIgnoreCase) || lines[2].Contains("GitHub", StringComparison.OrdinalIgnoreCase)))
                {
                    contactLine = lines[2];
                    startIndex = 3;
                }
            }
        }

        var sections = new List<ResumeSection>();
        ResumeSection? current = null;

        for (var i = startIndex; i < lines.Count; i++)
        {
            var line = lines[i];
            if (IsSectionHeader(line))
            {
                current = new ResumeSection(line.ToUpperInvariant());
                sections.Add(current);
                continue;
            }

            if (current is null)
            {
                current = new ResumeSection("RESUMO PROFISSIONAL");
                sections.Add(current);
            }

            if (line.StartsWith("• ") || line.StartsWith("- ") || line.StartsWith("* ") || line.StartsWith("– "))
                current.Blocks.Add(new ResumeBlock(BlockKind.Bullet, line.TrimStart('•', '-', '*', '–').Trim()));
            else if (line.Contains('|') || line.StartsWith("Tecnologias:", StringComparison.OrdinalIgnoreCase))
                current.Blocks.Add(new ResumeBlock(BlockKind.Subheading, line));
            else
                current.Blocks.Add(new ResumeBlock(BlockKind.Paragraph, line));
        }

        return new ParsedResume(fullName, headline, contactLine, sections);
    }

    private static bool IsSectionHeader(string line) =>
        KnownSectionHeaders.Any(h => string.Equals(line.Trim(), h, StringComparison.OrdinalIgnoreCase));

    private enum BlockKind
    {
        Paragraph,
        Subheading,
        Meta,
        Bullet
    }

    private sealed record ResumeBlock(BlockKind Kind, string Text);

    private sealed record ParsedResume(
        string FullName,
        string Headline,
        string ContactLine,
        List<ResumeSection> Sections);

    private sealed class ResumeSection(string title)
    {
        public string Title { get; } = title;
        public List<ResumeBlock> Blocks { get; } = [];
    }
}