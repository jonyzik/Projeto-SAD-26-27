using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using ParkWise.Core.Enums;

namespace ParkWise.Application.ScienceParks;

public sealed record ScienceParkXmlParseResult(IReadOnlyList<ScienceParkInput> Parks, IReadOnlyList<string> Errors);

/// <summary>Lê e valida (XSD + regras de negócio) um ficheiro de parques, sem tocar na base de dados.</summary>
public static class ScienceParkXmlParser
{
    private const string SchemaResource = "ParkWise.Application.parques.xsd";

    /// <summary>Limite de caracteres do ficheiro importado (cerca de 5 MB).</summary>
    public const int MaxCharactersInDocument = 5_000_000;

    private static readonly (string Element, CriterionKind Kind)[] CriterionElements =
    [
        ("rececionista", CriterionKind.Receptionist),
        ("wifi", CriterionKind.Wifi),
        ("salasReunioes", CriterionKind.MeetingRooms),
        ("estacionamento", CriterionKind.Parking),
        ("transportesPublicos", CriterionKind.PublicTransport),
        ("cantina", CriterionKind.CanteenOrRestaurant),
        ("lazer", CriterionKind.LeisureArea),
        ("climatizacao", CriterionKind.AirConditioning)
    ];

    public static ScienceParkXmlParseResult Parse(Stream xml)
    {
        ArgumentNullException.ThrowIfNull(xml);
        var errors = new List<string>();

        if (xml.CanSeek && xml.Length > MaxCharactersInDocument * 4L)
            return new ScienceParkXmlParseResult([], ["O ficheiro é demasiado grande para ser importado."]);

        var schemas = new XmlSchemaSet();
        using (var schemaStream = typeof(ScienceParkXmlParser).Assembly.GetManifestResourceStream(SchemaResource)
            ?? throw new InvalidOperationException("O esquema parques.xsd não está incluído no assembly."))
        using (var schemaReader = XmlReader.Create(schemaStream))
            schemas.Add(null, schemaReader);

        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxCharactersInDocument,
            ValidationType = ValidationType.Schema,
            Schemas = schemas
        };
        settings.ValidationEventHandler += (_, e) =>
        {
            if (e.Severity != XmlSeverityType.Error) return; // avisos não invalidam o ficheiro
            errors.Add(e.Exception is { LineNumber: > 0 } ex ? $"Linha {ex.LineNumber}: {e.Message}" : e.Message);
        };

        XDocument document;
        try
        {
            using var reader = XmlReader.Create(xml, settings);
            document = XDocument.Load(reader);
        }
        catch (XmlException ex)
        {
            return new ScienceParkXmlParseResult([], [$"XML inválido (linha {ex.LineNumber}): {ex.Message}"]);
        }

        if (errors.Count > 0 || document.Root is null) return new ScienceParkXmlParseResult([], errors);

        var parks = new List<ScienceParkInput>();
        foreach (var element in document.Root.Elements("parque"))
        {
            var criteria = element.Element("criterios")!;
            var scores = CriterionElements.ToDictionary(item => item.Kind, item => Number(criteria.Element(item.Element)!));
            parks.Add(new ScienceParkInput(
                Text(element, "nome")!, Text(element, "distrito")!, Text(element, "cidade")!,
                Text(element, "morada"), Text(element, "descricao"),
                Number(element.Element("precoM2")!), scores,
                OptionalCoordinate(element, "latitude"), OptionalCoordinate(element, "longitude")));
        }

        foreach (var park in parks)
            errors.AddRange(ScienceParkInputValidator.Validate(park).Select(error => $"Parque «{park.Name}»: {error}"));

        foreach (var duplicate in parks.GroupBy(park => park.Name.Trim(), StringComparer.OrdinalIgnoreCase).Where(group => group.Count() > 1))
            errors.Add($"O parque «{duplicate.Key}» aparece {duplicate.Count()} vezes no ficheiro.");

        return new ScienceParkXmlParseResult(errors.Count == 0 ? parks : [], errors);
    }

    private static string? Text(XElement parent, string name)
    {
        var value = parent.Element(name)?.Value.Trim();
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static double? OptionalCoordinate(XElement parent, string name) =>
        parent.Element(name) is { } element
            ? double.Parse(element.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture)
            : null;

    private static decimal Number(XElement element) =>
        decimal.Parse(element.Value.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture);
}
