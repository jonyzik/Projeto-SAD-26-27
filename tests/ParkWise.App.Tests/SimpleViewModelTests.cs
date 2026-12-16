using Microsoft.VisualStudio.TestTools.UnitTesting;
using ParkWise.App.ViewModels;
using ParkWise.Application.Simulations;
using ParkWise.Core;
using ParkWise.Core.Enums;

namespace ParkWise.App.Tests;

[TestClass]
public sealed class LoginViewModelTests
{
    private static LoginViewModel Create(out List<string> events)
    {
        var viewModel = new LoginViewModel();
        var log = new List<string>();
        viewModel.LoginSucceeded += () => log.Add("ok");
        events = log;
        return viewModel;
    }

    [TestMethod]
    public void EmptyFieldsAskToFillInTheForm()
    {
        var viewModel = Create(out var events);

        viewModel.LoginCommand.Execute(null);

        StringAssert.Contains(viewModel.ErrorMessage, "Preenche");
        Assert.AreEqual(0, events.Count);
    }

    [TestMethod]
    public void WrongCredentialsAreRejected()
    {
        var viewModel = Create(out var events);
        viewModel.Email = "teste@parkwise.pt";
        viewModel.Password = "errada";

        viewModel.LoginCommand.Execute(null);

        StringAssert.Contains(viewModel.ErrorMessage, "incorretos");
        Assert.AreEqual(0, events.Count);
    }

    [TestMethod]
    public void DemoCredentialsSucceedIgnoringCaseAndSpacesAndClearThePassword()
    {
        var viewModel = Create(out var events);
        viewModel.Email = "  TESTE@parkwise.PT ";
        viewModel.Password = "ParkWise123!";

        viewModel.LoginCommand.Execute(null);

        Assert.AreEqual(1, events.Count);
        Assert.AreEqual(string.Empty, viewModel.ErrorMessage);
        Assert.AreEqual(string.Empty, viewModel.Password);
    }

    [TestMethod]
    public void PasswordIsCaseSensitive()
    {
        var viewModel = Create(out var events);
        viewModel.Email = "teste@parkwise.pt";
        viewModel.Password = "parkwise123!";

        viewModel.LoginCommand.Execute(null);

        Assert.AreEqual(0, events.Count);
    }
}

[TestClass]
public sealed class NumberInputTests
{
    [TestMethod]
    [DataRow("12,5", 12.5)]
    [DataRow("12.5", 12.5)]
    [DataRow("1.234,56", 1234.56)]
    [DataRow(" 15 € ", 15)]
    [DataRow("7 %", 7)]
    [DataRow("-3", -3)]
    public void ParsesPortugueseAndInvariantDecimals(string text, double expected)
    {
        Assert.IsTrue(NumberInput.TryParseDecimal(text, out var value));
        Assert.AreEqual((decimal)expected, value);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("abc")]
    public void RejectsInvalidDecimals(string? text)
    {
        Assert.IsFalse(NumberInput.TryParseDecimal(text, out var value));
        Assert.AreEqual(0m, value);
    }

    [TestMethod]
    public void ParsesIntegersOnly()
    {
        Assert.IsTrue(NumberInput.TryParseInt(" 36 ", out var months));
        Assert.AreEqual(36, months);
        Assert.IsFalse(NumberInput.TryParseInt("3,5", out _));
        Assert.IsFalse(NumberInput.TryParseInt(null, out _));
    }

    [TestMethod]
    public void FormatsNumbersMoneyPercentAndDates()
    {
        Assert.AreEqual("12,5", NumberInput.Format(12.5m));
        Assert.AreEqual("—", NumberInput.Money(null));
        StringAssert.EndsWith(NumberInput.Money(1234.5m), "€");
        StringAssert.Contains(NumberInput.Money(1234.5m), "234,50");
        StringAssert.Contains(NumberInput.Percent(0.1234m), "12,3");
        StringAssert.Contains(NumberInput.Percent(0.1234m, 2), "12,34");
        Assert.AreEqual(16, NumberInput.LocalDate(new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc)).Length);
    }
}

[TestClass]
public sealed class AsyncParameterCommandTests
{
    [TestMethod]
    public async Task BlocksReentryWhileRunningAndRaisesCanExecuteChanged()
    {
        var gate = new TaskCompletionSource();
        var calls = 0;
        var raised = 0;
        var command = new AsyncParameterCommand(async _ => { calls++; await gate.Task; });
        command.CanExecuteChanged += (_, _) => raised++;

        command.Execute(null);
        Assert.IsFalse(command.CanExecute(null), "não deve permitir uma segunda execução em curso");
        command.Execute(null);
        Assert.AreEqual(1, calls);

        gate.SetResult();
        await WaitAsync(() => command.CanExecute(null));
        Assert.IsTrue(raised >= 2);
    }

    [TestMethod]
    public void RespectsTheCanExecuteCondition()
    {
        var allowed = false;
        var calls = 0;
        var command = new AsyncParameterCommand(_ => { calls++; return Task.CompletedTask; }, _ => allowed);

        command.Execute(null);
        Assert.AreEqual(0, calls);
        Assert.IsFalse(command.CanExecute(null));

        allowed = true;
        Assert.IsTrue(command.CanExecute(null));
    }

    [TestMethod]
    public void RelayCommandAlwaysExecutesWithTheParameter()
    {
        object? received = null;
        var command = new RelayCommand(parameter => received = parameter);

        Assert.IsTrue(command.CanExecute(null));
        command.Execute("x");

        Assert.AreEqual("x", received);
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) await Task.Delay(20);
        Assert.IsTrue(condition());
    }
}

[TestClass]
public sealed class SimulationItemViewModelTests
{
    private static CandidatePark Park(decimal? rent, int services = 8) =>
        new(Guid.NewGuid(), "Parque", "Porto", rent,
            ScienceParkServices(services));

    private static Dictionary<CriterionKind, decimal> ScienceParkServices(int count) =>
        EvaluationCriteria.Required
            .Select(criterion => criterion.Kind)
            .Where(kind => kind != CriterionKind.CompetitiveRentPerSquareMetre && kind != CriterionKind.GeographicLocation)
            .Take(count)
            .ToDictionary(kind => kind, _ => 5m);

    [TestMethod]
    public void SelectablePark_ExposesTextsAndNotifiesSelection()
    {
        var changes = 0;
        var viewModel = new SelectableParkViewModel(Park(12.5m, 6), () => changes++);

        StringAssert.Contains(viewModel.RentText, "/ m²");
        Assert.AreEqual("6/8 critérios avaliados", viewModel.EvaluationText);
        Assert.AreEqual("—", viewModel.EstimatedMonthlyCost);

        viewModel.IsSelected = true;
        viewModel.IsSelected = true;   // sem alteração: não volta a notificar
        viewModel.EstimatedMonthlyCost = "1.500,00 € / mês";

        Assert.AreEqual(1, changes);
        Assert.IsTrue(viewModel.IsSelected);
        Assert.AreEqual("1.500,00 € / mês", viewModel.EstimatedMonthlyCost);
    }

    [TestMethod]
    public void SelectablePark_WithoutPriceSaysSo()
    {
        Assert.AreEqual("Sem preço", new SelectableParkViewModel(Park(null), () => { }).RentText);
        Assert.AreEqual("Sem preço", new SelectableParkViewModel(Park(0m), () => { }).RentText);
    }

    [TestMethod]
    public void CriterionImportance_IsRoundedAndClamped()
    {
        var changes = 0;
        var viewModel = new CriterionPreferenceViewModel(CriterionKind.Wifi, "Wi-Fi", () => changes++);

        viewModel.Importance = 7.4;
        Assert.AreEqual(7, viewModel.ImportanceValue);
        viewModel.Importance = 100;
        Assert.AreEqual(ImportanceScale.Maximum, viewModel.ImportanceValue);
        viewModel.Importance = -5;
        Assert.AreEqual(ImportanceScale.Minimum, viewModel.ImportanceValue);
        StringAssert.StartsWith(viewModel.ImportanceText, $"{ImportanceScale.Minimum} ·");
        Assert.AreEqual(3, changes);
    }

    [TestMethod]
    public void PriceCriterionCannotBeMandatory()
    {
        var price = new CriterionPreferenceViewModel(CriterionKind.CompetitiveRentPerSquareMetre, "Preço", () => { });
        var wifi = new CriterionPreferenceViewModel(CriterionKind.Wifi, "Wi-Fi", () => { });

        price.IsMandatory = true;
        wifi.IsMandatory = true;

        Assert.IsFalse(price.CanBeMandatory);
        Assert.IsFalse(price.IsMandatory);
        Assert.IsTrue(wifi.IsMandatory);
    }

    [TestMethod]
    public void CriterionWeightFormatsAsPercentage()
    {
        var viewModel = new CriterionPreferenceViewModel(CriterionKind.Wifi, "Wi-Fi", () => { })
        {
            Weight = 0.25m,
            BarValue = 0.5
        };

        StringAssert.Contains(viewModel.WeightText, "25");
        Assert.AreEqual(0.5, viewModel.BarValue);
    }

    private static ParkSimulationResult Result(bool eligible, int? ranking, decimal score, decimal? monthly) =>
        new(Guid.NewGuid(), "Alfa", "Porto", ranking, score, eligible,
            eligible ? [] : ["Sem preço por m² válido."],
            monthly is { } m ? new OperationalCost(m, m * 12, m * 36) : null,
            eligible
                ? [new CriterionContribution(CriterionKind.Wifi, "Rede Wi-Fi", 0.2m, 0.02m),
                   new CriterionContribution(CriterionKind.Parking, "Estacionamento", 0.4m, 0.04m)]
                : [],
            eligible ? ["Rede Wi-Fi"] : [],
            eligible ? ["Estacionamento"] : []);

    [TestMethod]
    public void ResultRow_ForAnEligiblePark()
    {
        var row = new ResultRowViewModel(Result(true, 1, 0.2m, 1200m), maxScore: 0.4m);

        Assert.AreEqual("1.º", row.RankText);
        Assert.AreEqual("Elegível", row.StatusText);
        Assert.AreEqual(0.5, row.ScoreBar, 1e-9);
        Assert.AreEqual(1200.0, row.MonthlyCostBar);
        Assert.IsTrue(row.HasContributions);
        Assert.AreEqual("Estacionamento", row.Contributions[0].Name, "ordenadas pela maior contribuição");
        Assert.AreEqual(1.0, row.Contributions[0].Bar, 1e-9);
        Assert.AreEqual("Rede Wi-Fi", row.StrengthsText);
        Assert.AreEqual("Estacionamento", row.WeaknessesText);
        Assert.AreEqual(3, row.CostLines.Count);
    }

    [TestMethod]
    public void ResultRow_ForAnExcludedPark()
    {
        var row = new ResultRowViewModel(Result(false, null, 0m, null), maxScore: 0.4m);

        Assert.AreEqual("—", row.RankText);
        Assert.AreEqual("—", row.ScoreText);
        Assert.AreEqual(0, row.ScoreBar);
        Assert.AreEqual("—", row.MonthlyCostText);
        StringAssert.Contains(row.StatusText, "Sem preço");
        Assert.IsFalse(row.HasContributions);
        Assert.AreEqual("—", row.StrengthsText);
        Assert.AreEqual("—", row.WeaknessesText);
        Assert.IsFalse(row.IsEligible);
    }
}
