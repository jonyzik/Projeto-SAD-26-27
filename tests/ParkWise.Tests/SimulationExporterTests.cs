using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ParkWise.Application.SimulationResults;
using ParkWise.Application.Simulations;
using ParkWise.Core.Enums;

namespace ParkWise.Tests;

[TestClass]
public sealed class SimulationExporterTests
{
    private static readonly DateTime FixedDate = new(2026, 12, 16, 14, 30, 0, DateTimeKind.Utc);

    private static SimulationOutcome Run(IReadOnlyList<CandidatePark> parks, string name = "Simulação de teste",
        bool demonstration = false, IReadOnlyCollection<CriterionKind>? mandatory = null,
        IReadOnlyDictionary<CriterionKind, int>? importance = null)
    {
        var engine = new SimulationEngine(new EigenvectorAhpEngine());
        var request = SimulationTestData.Request(parks, importance, mandatory: mandatory, name: name);
        return engine.Run(request, parks, FixedDate, demonstration);
    }

    private static List<CandidatePark> FourParksAndOneWithoutPrice() =>
    [
        SimulationTestData.Park("Alfa", 10m, 8m, "Porto"),
        SimulationTestData.Park("Beta", 15m, 9m, "Lisboa"),
        SimulationTestData.Park("Gama", 8m, 5m, "Porto"),
        SimulationTestData.Park("Delta", 12m, 6m, "Coimbra"),
        SimulationTestData.Park("Sem preço", null, 7m, "Braga")
    ];

    private static string TempPdf() => Path.Combine(Path.GetTempPath(), $"parkwise-test-{Guid.NewGuid():N}.pdf");

    private static void AssertValidPdf(SimulationOutcome outcome)
    {
        var path = TempPdf();
        try
        {
            SimulationPdfExporter.Export(outcome, path);
            Assert.IsTrue(File.Exists(path), "o PDF não foi criado");
            var bytes = File.ReadAllBytes(path);
            Assert.IsTrue(bytes.Length > 2_000, $"PDF demasiado pequeno ({bytes.Length} bytes)");
            Assert.AreEqual("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    // ---------------- CSV ----------------

    [TestMethod]
    public void CsvHasHeaderAndOneRowPerPark()
    {
        var outcome = Run(FourParksAndOneWithoutPrice());

        var lines = SimulationCsvExporter.ToCsv(outcome).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        Assert.AreEqual(1 + 5, lines.Length);
        Assert.IsTrue(lines[0].Contains("\"Parque\"") && lines[0].Contains("\"Pontuação AHP\""));
        Assert.AreEqual(22, lines[0].Split(';').Length);
    }

    [TestMethod]
    public void CsvListsEligibleParksByRankingAndExcludedOnesLast()
    {
        var outcome = Run(FourParksAndOneWithoutPrice());

        var lines = SimulationCsvExporter.ToCsv(outcome).Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        var firstRanked = outcome.BestResult!.ParkName;
        StringAssert.Contains(lines[1], $"\"{firstRanked}\"");
        StringAssert.Contains(lines[5], "\"Sem preço\"");
        StringAssert.Contains(lines[5], "\"Não\"");           // não elegível
        StringAssert.Contains(lines[5], "Sem preço por m² válido");
    }

    [TestMethod]
    public void CsvEscapesQuotesAndFormulaInjection()
    {
        var parks = new List<CandidatePark>
        {
            SimulationTestData.Park("=SOMA(A1)", 10m, 8m),
            SimulationTestData.Park("Parque \"Aspas\"", 12m, 7m)
        };
        var outcome = Run(parks, name: "+Perigosa");

        var csv = SimulationCsvExporter.ToCsv(outcome);

        StringAssert.Contains(csv, "\"'=SOMA(A1)\"");    // prefixo para neutralizar fórmulas
        StringAssert.Contains(csv, "\"'+Perigosa\"");
        StringAssert.Contains(csv, "\"Parque \"\"Aspas\"\"\"");  // aspas duplicadas
    }

    [TestMethod]
    public void CsvUsesPortugueseNumberFormatAndMarksDemonstration()
    {
        var outcome = Run(FourParksAndOneWithoutPrice(), demonstration: true);

        var csv = SimulationCsvExporter.ToCsv(outcome);
        var firstDataRow = csv.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries)[1];

        StringAssert.Contains(firstDataRow, "0,");       // vírgula decimal
        Assert.IsFalse(firstDataRow.Contains("0."));
        StringAssert.EndsWith(firstDataRow, "\"Sim\"");  // simulação de demonstração
    }

    [TestMethod]
    public void CsvRejectsNullOutcome() =>
        Assert.ThrowsExactly<ArgumentNullException>(() => SimulationCsvExporter.ToCsv(null!));

    // ---------------- PDF ----------------

    [TestMethod]
    public void PdfIsGeneratedForAFullSimulation() => AssertValidPdf(Run(FourParksAndOneWithoutPrice()));

    [TestMethod]
    public void PdfIsGeneratedForASavedSimulationWithDescription()
    {
        var parks = FourParksAndOneWithoutPrice();
        var outcome = Run(parks) with { Id = Guid.NewGuid(), Description = "Pré Milestone 2" };

        AssertValidPdf(outcome);
    }

    [TestMethod]
    public void PdfIsGeneratedWithASingleEligiblePark()
    {
        var parks = new List<CandidatePark>
        {
            SimulationTestData.Park("Único", 10m, 8m),
            SimulationTestData.Park("Sem preço", null, 7m)
        };

        AssertValidPdf(Run(parks));
    }

    [TestMethod]
    public void PdfIsGeneratedWhenNoParkIsEligible()
    {
        var parks = new List<CandidatePark>
        {
            SimulationTestData.Park("A", null),
            SimulationTestData.Park("B", null)
        };

        AssertValidPdf(Run(parks));
    }

    [TestMethod]
    public void PdfIsGeneratedWhenMandatoryCriterionExcludesParks()
    {
        var parks = new List<CandidatePark>
        {
            SimulationTestData.Park("Com transportes", 10m, 7m),
            SimulationTestData.Park("Sem transportes", 9m, 7m,
                overrides: new Dictionary<CriterionKind, decimal> { [CriterionKind.PublicTransport] = 0m }),
            SimulationTestData.Park("Outro", 11m, 6m)
        };

        AssertValidPdf(Run(parks, mandatory: [CriterionKind.PublicTransport]));
    }

    [TestMethod]
    public void PdfIsGeneratedForManyParksAndNonDefaultImportance()
    {
        var parks = Enumerable.Range(1, 16)
            .Select(i => SimulationTestData.Park($"Parque {i:00}", 8m + i, 3m + i % 6, i % 2 == 0 ? "Porto" : "Lisboa"))
            .ToList();
        var importance = SimulationTestData.Criteria.ToDictionary(kind => kind, kind => kind == CriterionKind.Wifi ? 9 : 2);

        AssertValidPdf(Run(parks, demonstration: true, importance: importance));
    }

    [TestMethod]
    public void PdfRejectsNullOutcomeAndEmptyPath()
    {
        var outcome = Run(FourParksAndOneWithoutPrice());

        Assert.ThrowsExactly<ArgumentNullException>(() => SimulationPdfExporter.Export(null!, TempPdf()));
        Assert.ThrowsExactly<ArgumentException>(() => SimulationPdfExporter.Export(outcome, " "));
    }
}
