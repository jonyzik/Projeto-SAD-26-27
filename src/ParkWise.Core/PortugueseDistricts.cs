namespace ParkWise.Core;

/// <summary>Distritos (e regiões autónomas) aceites na localização dos parques; igual à enumeração do parques.xsd.</summary>
public static class PortugueseDistricts
{
    public static IReadOnlyList<string> All { get; } =
    [
        "Aveiro", "Beja", "Braga", "Bragança", "Castelo Branco", "Coimbra", "Évora", "Faro", "Guarda", "Leiria",
        "Lisboa", "Portalegre", "Porto", "Santarém", "Setúbal", "Viana do Castelo", "Vila Real", "Viseu",
        "Açores", "Madeira"
    ];

    public static bool IsValid(string? value) => value is not null && All.Contains(value, StringComparer.Ordinal);
}
