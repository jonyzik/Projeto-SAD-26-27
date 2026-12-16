using ParkWise.Core;
using ParkWise.Core.Enums;

namespace ParkWise.Application.ScienceParks;

public static class ScienceParkInputValidator
{
    public const decimal MinimumScore = 0m;
    public const decimal MaximumScore = 10m;

    /// <summary>Critérios com pontuação própria: serviços, sem localização (cidade) ou preço.</summary>
    public static IReadOnlyList<CriterionKind> ScoredCriteria { get; } =
        EvaluationCriteria.Required
            .Select(criterion => criterion.Kind)
            .Where(kind => kind != CriterionKind.CompetitiveRentPerSquareMetre &&
                kind != CriterionKind.GeographicLocation)
            .ToArray();

    public static IReadOnlyList<string> Validate(ScienceParkInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(input.Name)) errors.Add("O nome é obrigatório.");
        else if (input.Name.Trim().Length > 200) errors.Add("O nome pode ter no máximo 200 caracteres.");

        if (!PortugueseDistricts.IsValid(input.District)) errors.Add($"Distrito inválido: «{input.District}».");

        if (string.IsNullOrWhiteSpace(input.City)) errors.Add("A cidade é obrigatória.");
        else if (input.City.Trim().Length > 120) errors.Add("A cidade pode ter no máximo 120 caracteres.");

        if (input.Address?.Trim().Length > 300) errors.Add("A morada pode ter no máximo 300 caracteres.");
        if (input.Description?.Trim().Length > 2000) errors.Add("A descrição pode ter no máximo 2000 caracteres.");

        if (input.MonthlyRentPerSquareMetre <= 0)
            errors.Add("O preço mensal por m² tem de ser positivo.");
        else if (input.MonthlyRentPerSquareMetre != decimal.Round(input.MonthlyRentPerSquareMetre, 2)
                 || input.MonthlyRentPerSquareMetre >= 10_000_000_000m)
            errors.Add("O preço mensal por m² admite no máximo duas casas decimais.");

        if (input.Latitude.HasValue != input.Longitude.HasValue)
            errors.Add("A latitude e a longitude têm de ser indicadas em conjunto.");
        else if (input.Latitude.HasValue &&
                 !new ScienceParkCoordinates(input.Latitude.Value, input.Longitude!.Value).IsValid)
            errors.Add("As coordenadas são inválidas (latitude entre -90 e 90; longitude entre -180 e 180).");

        foreach (var kind in ScoredCriteria)
        {
            var name = EvaluationCriteria.Required.First(criterion => criterion.Kind == kind).Name;
            if (input.Scores is null || !input.Scores.TryGetValue(kind, out var score))
                errors.Add($"Falta a pontuação de «{name}».");
            else if (score < MinimumScore || score > MaximumScore)
                errors.Add($"A pontuação de «{name}» tem de estar entre 0 e 10 (0 = não existe).");
        }

        return errors;
    }
}
