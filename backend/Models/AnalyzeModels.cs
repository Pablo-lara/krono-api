namespace Krono.Api.Models;

public sealed record AnaliseCurriculoResponse(
    int ScoreAderencia,
    string ResumoDiagnostico,
    List<string> PalavrasChavePresentes,
    List<string> PalavrasChaveFaltantes,
    List<string> PontosFortes,
    List<string> LacunasCriticas,
    List<SugestaoReescritaDto> SugestoesReescrita,
    CurriculoReescritoDto? CurriculoReescrito = null
);

public sealed record SugestaoReescritaDto(
    string Secao,
    string TrechoOriginal,
    string TrechoSugerido,
    string Motivo
);

public sealed record CurriculoReescritoDto(
    string NomeCompleto,
    string TituloProfissional,
    string Contato,
    string ResumoProfissional,
    List<ExperienciaCurriculoDto> Experiencias,
    List<ProjetoCurriculoDto>? Projetos,
    List<HabilidadeCategoriaDto> Habilidades,
    List<string> Formacao,
    List<string>? Idiomas
);

public sealed record ExperienciaCurriculoDto(
    string Cargo,
    string Empresa,
    string Periodo,
    List<string> Bullets
);

public sealed record ProjetoCurriculoDto(
    string Nome,
    string? Stack,
    string? Descricao,
    List<string> Bullets
);

public sealed record HabilidadeCategoriaDto(
    string Categoria,
    List<string> Itens
);