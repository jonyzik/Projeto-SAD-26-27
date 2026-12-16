using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ParkWise.Application.ScienceParks;
using ParkWise.Core.Enums;

namespace ParkWise.Tests;

[TestClass]
public sealed class ScienceParkManagementTests
{
    private static ScienceParkInput Input(string name = "Parque Teste", string district = "Lisboa", decimal rent = 10m, decimal score = 5m) =>
        new(name, district, "Oeiras", null, null, rent,
            ScienceParkInputValidator.ScoredCriteria.ToDictionary(kind => kind, _ => score));

    private static string Xml(string name = "TagusPark", string district = "Lisboa", string wifi = "9", string price = "15.00") => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <parques>
          <parque>
            <nome>{name}</nome><distrito>{district}</distrito><cidade>Oeiras</cidade>
            <precoM2>{price}</precoM2>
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
