using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ParkWise.Application.ScienceParks;
using ParkWise.Core.Enums;

namespace ParkWise.Tests;

[TestClass]
public sealed class ScienceParkManagementTests
{
    private static ScienceParkInput Input(string name = "Parque Teste", string district = "Lisboa", decimal rent = 10m, decimal score = 5m,
        double? latitude = null, double? longitude = null) =>
        new(name, district, "Oeiras", null, null, rent,
            ScienceParkInputValidator.ScoredCriteria.ToDictionary(kind => kind, _ => score), latitude, longitude);

    private static string Xml(string name = "TagusPark", string district = "Lisboa", string wifi = "9", string price = "15.00", string coordinates = "") => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <parques>
          <parque>
            <nome>{name}</nome><distrito>{district}</distrito><cidade>Oeiras</cidade>
            <precoM2>{price}</precoM2>{coordinates}
            <criterios>
              <rececionista>8</rececionista><wifi>{wifi}</wifi><salasReunioes>9</salasReunioes>
              <estacionamento>8</estacionamento><transportesPublicos>0</transportesPublicos>
              <cantina>9</cantina><lazer>7</lazer><climatizacao>8</climatizacao>
            </criterios>
          </parque>
        </parques>
        """;

    private static ScienceParkXmlParseResult Parse(string xml) => ScienceParkXmlParser.Parse(new MemoryStream(Encoding.UTF8.GetBytes(xml)));

    [TestMethod]
    public void ValidInputHasNoErrors() => Assert.AreEqual(0, ScienceParkInputValidator.Validate(Input()).Count);

    [TestMethod]
    public void ScoreZeroMeansServiceMissingAndIsAccepted() =>
        Assert.AreEqual(0, ScienceParkInputValidator.Validate(Input(score: 0m)).Count);

    [TestMethod]
    public void RejectsOutOfRangeScoreUnknownDistrictAndNonPositivePrice()
    {
        Assert.IsTrue(ScienceParkInputValidator.Validate(Input(score: 11m)).Count > 0);
        Assert.IsTrue(ScienceParkInputValidator.Validate(Input(score: -1m)).Count > 0);
        Assert.IsTrue(ScienceParkInputValidator.Validate(Input(district: "Narnia")).Count > 0);
        Assert.IsTrue(ScienceParkInputValidator.Validate(Input(rent: 0m)).Count > 0);
    }

    [TestMethod]
    public void ScoredCriteriaAreTheEightServicesWithoutPrice()
    {
        Assert.AreEqual(8, ScienceParkInputValidator.ScoredCriteria.Count);
        Assert.IsFalse(ScienceParkInputValidator.ScoredCriteria.Contains(CriterionKind.CompetitiveRentPerSquareMetre));
        Assert.IsFalse(ScienceParkInputValidator.ScoredCriteria.Contains(CriterionKind.GeographicLocation));
    }

    [TestMethod]
    public void ParsesValidXmlKeepingZeroScores()
    {
        var result = Parse(Xml());

        Assert.AreEqual(0, result.Errors.Count, string.Join("; ", result.Errors));
        Assert.AreEqual(1, result.Parks.Count);
        Assert.AreEqual("TagusPark", result.Parks[0].Name);
        Assert.AreEqual(15.00m, result.Parks[0].MonthlyRentPerSquareMetre);
        Assert.AreEqual(0m, result.Parks[0].Scores[CriterionKind.PublicTransport]);
        Assert.AreEqual(9m, result.Parks[0].Scores[CriterionKind.Wifi]);
    }

    [TestMethod]
    public void ParsesOptionalCoordinates()
    {
        var result = Parse(Xml(coordinates: "<latitude>38.740554</latitude><longitude>-9.304255</longitude>"));

        Assert.AreEqual(0, result.Errors.Count, string.Join("; ", result.Errors));
        Assert.AreEqual(38.740554, result.Parks[0].Latitude);
        Assert.AreEqual(-9.304255, result.Parks[0].Longitude);
    }

    [TestMethod]
    public void XmlWithoutCoordinatesLeavesThemNull()
    {
        var result = Parse(Xml());

        Assert.AreEqual(0, result.Errors.Count, string.Join("; ", result.Errors));
        Assert.IsNull(result.Parks[0].Latitude);
        Assert.IsNull(result.Parks[0].Longitude);
    }

    [TestMethod]
    public void RejectsXmlWithOutOfRangeOrIncompleteCoordinates()
    {
        Assert.IsTrue(Parse(Xml(coordinates: "<latitude>91</latitude><longitude>-9</longitude>")).Errors.Count > 0);
        Assert.IsTrue(Parse(Xml(coordinates: "<latitude>38</latitude><longitude>-181</longitude>")).Errors.Count > 0);
        Assert.IsTrue(Parse(Xml(coordinates: "<latitude>38.1234567</latitude><longitude>-9</longitude>")).Errors.Count > 0, "mais de 6 casas decimais");
        Assert.IsTrue(Parse(Xml(coordinates: "<latitude>38.74</latitude>")).Errors.Count > 0, "latitude sem longitude");
    }

    [TestMethod]
    public void ValidatorChecksCoordinates()
    {
        Assert.AreEqual(0, ScienceParkInputValidator.Validate(Input(latitude: 38.74, longitude: -9.30)).Count);
        Assert.IsTrue(ScienceParkInputValidator.Validate(Input(latitude: 38.74)).Count > 0);
        Assert.IsTrue(ScienceParkInputValidator.Validate(Input(longitude: -9.30)).Count > 0);
        Assert.IsTrue(ScienceParkInputValidator.Validate(Input(latitude: 95, longitude: -9.30)).Count > 0);
        Assert.IsTrue(ScienceParkInputValidator.Validate(Input(latitude: double.NaN, longitude: -9.30)).Count > 0);
    }

    [TestMethod]
    public void RepositorySampleFileIsValidAndHasCoordinatesForEveryPark()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "database", "parques.xml")))
            directory = directory.Parent;
        if (directory is null)
            Assert.Inconclusive("database/parques.xml não encontrado a partir da pasta de testes.");

        using var stream = File.OpenRead(Path.Combine(directory.FullName, "database", "parques.xml"));
        var result = ScienceParkXmlParser.Parse(stream);

        Assert.AreEqual(0, result.Errors.Count, string.Join("; ", result.Errors));
        Assert.AreEqual(10, result.Parks.Count);
        Assert.IsTrue(result.Parks.All(park => park.Latitude.HasValue && park.Longitude.HasValue),
            "todos os parques do ficheiro de exemplo devem ter coordenadas");
        Assert.IsTrue(result.Parks.All(park => new ScienceParkCoordinates(park.Latitude!.Value, park.Longitude!.Value).IsValid));
    }

    [TestMethod]
    public void RejectsXmlThatBreaksTheSchema()
    {
        Assert.IsTrue(Parse(Xml(wifi: "11")).Errors.Count > 0);
        Assert.IsTrue(Parse(Xml(district: "Narnia")).Errors.Count > 0);
        Assert.IsTrue(Parse(Xml(price: "0")).Errors.Count > 0);
        Assert.IsTrue(Parse("<parques>").Errors.Count > 0);
    }

    [TestMethod]
    public void RejectsOversizedFile()
    {
        var huge = Xml().Replace("<parque>", "<!--" + new string('a', ScienceParkXmlParser.MaxCharactersInDocument + 10) + "--><parque>");
        var result = Parse(huge);

        Assert.IsTrue(result.Errors.Count > 0);
        Assert.AreEqual(0, result.Parks.Count);
    }

    [TestMethod]
    public void RejectsDuplicateNamesInsideTheFile()
    {
        var one = Xml();
        var twoParks = one.Replace("</parques>", one[(one.IndexOf("<parque>", StringComparison.Ordinal))..]);
        var result = Parse(twoParks);

        Assert.IsTrue(result.Errors.Any(error => error.Contains("aparece 2 vezes")));
        Assert.AreEqual(0, result.Parks.Count);
    }

    [TestMethod]
    public void LocationSearchMatchesDistrictOrCity()
    {
        var park = new SciencePark(Guid.NewGuid(), "TagusPark", "Oeiras", "", 15m,
            new Dictionary<CriterionKind, bool>(), null, "Lisboa");

        Assert.AreEqual(1, ScienceParkSearch.Filter([park], null, "lisboa", [], null, null).Count);
        Assert.AreEqual(1, ScienceParkSearch.Filter([park], null, "Oeiras", [], null, null).Count);
        Assert.AreEqual(0, ScienceParkSearch.Filter([park], null, "Porto", [], null, null).Count);
    }
}
