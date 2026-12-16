using ParkWise.Core.Enums;

namespace ParkWise.Application.ScienceParks;

/// <summary>
/// Dados para registar ou editar um parque. <see cref="Scores"/> tem os 8 critérios pontuados (0 a 10; 0 = não existe);
/// o critério «preço» vem de <see cref="MonthlyRentPerSquareMetre"/> e a localização de <see cref="District"/> e <see cref="City"/>.
/// <see cref="Latitude"/> e <see cref="Longitude"/> são opcionais (mapa): ou vêm as duas ou nenhuma.
/// </summary>
public sealed record ScienceParkInput(
    string Name,
    string District,
    string City,
    string? Address,
    string? Description,
    decimal MonthlyRentPerSquareMetre,
    IReadOnlyDictionary<CriterionKind, decimal> Scores,
    double? Latitude = null,
    double? Longitude = null);

public sealed record ScienceParkDetails(
    Guid Id,
    string Name,
    string District,
    string City,
    string? Address,
    string? Description,
    decimal? MonthlyRentPerSquareMetre,
    IReadOnlyDictionary<CriterionKind, decimal> Scores,
    DateTime CreatedAtUtc);

public sealed record ScienceParkSaveResult(Guid? Id, IReadOnlyList<string> Errors)
{
    public bool Succeeded => Id.HasValue && Errors.Count == 0;
    public static ScienceParkSaveResult Success(Guid id) => new(id, []);
    public static ScienceParkSaveResult Failure(IReadOnlyList<string> errors) => new(null, errors);
}

public sealed record ScienceParkImportResult(int Created, int Updated, IReadOnlyList<string> Errors)
{
    public bool Succeeded => Errors.Count == 0;
}

/// <summary>Registo, edição e consulta de parques (RF3). A pesquisa (RF5) continua em <see cref="IScienceParkCatalog"/> + <see cref="ScienceParkSearch"/>.</summary>
public interface IScienceParkService
{
    Task<ScienceParkDetails?> GetAsync(Guid id, CancellationToken cancellationToken = default);
    Task<ScienceParkSaveResult> CreateAsync(ScienceParkInput input, CancellationToken cancellationToken = default);
    Task<ScienceParkSaveResult> UpdateAsync(Guid id, ScienceParkInput input, CancellationToken cancellationToken = default);
}

/// <summary>Importação de parques a partir de XML validado pelo parques.xsd (RF4). Tudo ou nada: com erros, nada é gravado.</summary>
public interface IScienceParkImporter
{
    Task<ScienceParkImportResult> ImportXmlAsync(Stream xml, CancellationToken cancellationToken = default);
}
