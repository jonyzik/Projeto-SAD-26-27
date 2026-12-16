
using System.Globalization;
using ParkWise.Application.Simulations;

namespace ParkWise.Application.SimulationResults;

/// <summary>
/// Exporta os resultados de uma simulação para CSV.
/// Inclui parques elegíveis e não elegíveis, custos e critérios AHP.
/// </summary>
public static class SimulationCsvExporter
{
    private static readonly CultureInfo PortugueseCulture =
        CultureInfo.GetCultureInfo("pt-PT");

    private static readonly string[] Headers =
    [
        "ID da simulação",
        "Nome da simulação",
        "Data de execução",
        "Descrição",
        "Área necessária (m²)",
        "Duração do contrato (meses)",
        "Rácio de consistência",
        "Parque ID",
        "Parque",
        "Cidade",
        "Ranking",
        "Elegível",
        "Pontuação AHP",
        "Custo mensal (€)",
        "Custo anual (€)",
        "Custo total do contrato (€)",
        "Pontos fortes",
        "Pontos fracos",
        "Motivos de exclusão",
        "Contribuições dos critérios",
        "Pesos dos critérios",
        "Simulação de demonstração"
    ];

    public static string ToCsv(SimulationOutcome outcome)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        var lines = new List<string>
        {
            string.Join(";", Headers.Select(EscapeText))
        };

        var weights = string.Join(" | ",
            outcome.Weights.Select(weight =>
                $"{weight.Name}: {Format(weight.Weight)} " +
                $"(importância: {weight.Importance}, " +
                $"obrigatório: {(weight.IsMandatory ? "Sim" : "Não")})"));

        var orderedResults = outcome.Results
            .OrderBy(result => result.Ranking ?? int.MaxValue)
            .ThenBy(result => result.ParkName);

        foreach (var result in orderedResults)
        {
            var contributions = string.Join(" | ",
                result.Contributions
                    .OrderByDescending(c => c.WeightedContribution)
                    .Select(c =>
                        $"{c.Name}: prioridade local {Format(c.LocalPriority)}, " +
                        $"contribuição ponderada {Format(c.WeightedContribution)}"));

            var row = new[]
            {
                EscapeText(outcome.Id?.ToString() ?? string.Empty),
                EscapeText(outcome.Name),
                EscapeText(outcome.ExecutedAtUtc.ToString(
                    "yyyy-MM-dd HH:mm:ss",
                    CultureInfo.InvariantCulture)),
                EscapeText(outcome.Description),
                Format(outcome.Needs.RequiredAreaSquareMetres),
                outcome.Needs.ContractDurationMonths.ToString(PortugueseCulture),
                Format(outcome.Consistency.ConsistencyRatio),
                EscapeText(result.ParkId.ToString()),
                EscapeText(result.ParkName),
                EscapeText(result.City),
                result.Ranking?.ToString(PortugueseCulture) ?? string.Empty,
                EscapeText(result.IsEligible ? "Sim" : "Não"),
                Format(result.Score),
                Format(result.Costs?.Monthly),
                Format(result.Costs?.Annual),
                Format(result.Costs?.ContractTotal),
                EscapeText(string.Join(" | ", result.Strengths)),
                EscapeText(string.Join(" | ", result.Weaknesses)),
                EscapeText(string.Join(" | ", result.ExclusionReasons)),
                EscapeText(contributions),
                EscapeText(weights),
                EscapeText(outcome.IsDemonstration ? "Sim" : "Não")
            };

            lines.Add(string.Join(";", row));
        }

        return string.Join(Environment.NewLine, lines) + Environment.NewLine;
    }

    private static string Format(decimal? value)
    {
        return value?.ToString("0.####", PortugueseCulture) ?? string.Empty;
    }

    private static string EscapeText(string? value)
    {
        value ??= string.Empty;

        // Previne a execução de fórmulas em folhas de cálculo
        // quando os dados textuais começam por caracteres perigosos.
        var trimmed = value.TrimStart();

        if (trimmed.Length > 0 && "=+-@".Contains(trimmed[0]))
        {
            value = "'" + value;
        }

        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}
