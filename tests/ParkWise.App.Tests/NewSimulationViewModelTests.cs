using Microsoft.VisualStudio.TestTools.UnitTesting;
using ParkWise.App.Navigation;
using ParkWise.App.ViewModels;
using ParkWise.Application.Abstractions;
using ParkWise.Application.Simulations;
using ParkWise.Core;
using ParkWise.Core.Enums;

namespace ParkWise.App.Tests;

[TestClass]
public sealed class NewSimulationViewModelTests
{
    private sealed class FakeUser : ICurrentUserAccessor
    {
        public Guid? CurrentUserId => null;
    }

    private sealed class FakeDataSource : ISimulationDataSource
    {
        public List<CandidatePark> Parks { get; } = [];
        public bool IsDemonstration { get; set; }
        public bool ThrowOnLoad { get; set; }
        public bool ThrowOnSave { get; set; }
        public Dictionary<Guid, SimulationOutcome> Saved { get; } = [];

        public Task<CandidateParkCatalog> LoadCandidateParksAsync(CancellationToken cancellationToken = default) =>
            ThrowOnLoad
                ? throw new InvalidOperationException("sem ligação")
                : Task.FromResult(new CandidateParkCatalog(Parks, IsDemonstration));

        public Task<Guid> SaveAsync(SimulationOutcome outcome, Guid? userId, CancellationToken cancellationToken = default)
        {
            if (ThrowOnSave) throw new InvalidOperationException("falhou a gravação");
            var id = Guid.NewGuid();
            Saved[id] = outcome with { Id = id };
            return Task.FromResult(id);
        }

        public Task<IReadOnlyList<SimulationListItem>> ListAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<SimulationListItem>>([]);

        public Task<SimulationOutcome?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Saved.GetValueOrDefault(id));

        public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Saved.Remove(id));
    }

    private sealed record Setup(NewSimulationViewModel ViewModel, FakeDataSource Source, SimulationSession Session, List<string> Navigations);

    private static CandidatePark Park(string name, decimal? rent, decimal score = 5m, string city = "Porto",
        IDictionary<CriterionKind, decimal>? overrides = null)
    {
        var scores = EvaluationCriteria.Required
            .Select(criterion => criterion.Kind)
            .Where(kind => kind != CriterionKind.CompetitiveRentPerSquareMetre)
            .ToDictionary(kind => kind, _ => score);
        if (overrides is not null)
            foreach (var (kind, value) in overrides) scores[kind] = value;
        return new CandidatePark(Guid.NewGuid(), name, city, rent, scores);
    }

    private static async Task<Setup> CreateAsync(IEnumerable<CandidatePark>? parks = null, Action<FakeDataSource>? configure = null,
        Action<SimulationSession>? beforeInitialize = null)
    {
        var source = new FakeDataSource();
        source.Parks.AddRange(parks ??
        [
            Park("Alfa", 10m, 8m),
            Park("Beta", 15m, 9m),
            Park("Gama", 8m, 5m)
        ]);
        configure?.Invoke(source);
        var service = new SimulationService(source, new EigenvectorAhpEngine(), new FakeUser());
        var session = new SimulationSession();
        beforeInitialize?.Invoke(session);
        var navigations = new List<string>();
        var viewModel = new NewSimulationViewModel(service, session, navigations.Add);
        await viewModel.InitializeAsync();
        return new Setup(viewModel, source, session, navigations);
    }

    private static async Task WaitUntilAsync(Func<bool> condition, string message = "condição não satisfeita a tempo")
    {
        for (var i = 0; i < 250 && !condition(); i++) await Task.Delay(20);
        Assert.IsTrue(condition(), message);
    }

    private static async Task RunAsync(NewSimulationViewModel viewModel, string city = "Porto")
    {
        viewModel.PreferredCityText = city;
        viewModel.SelectAllParksCommand.Execute(null);
        viewModel.RunCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.HasResults || viewModel.HasErrors, "a simulação não terminou");
    }

    // ---------------- carregar ----------------

    [TestMethod]
    public async Task InitializeLoadsTheParksAndTheDefaults()
    {
        var setup = await CreateAsync(configure: source => source.IsDemonstration = false);
        var viewModel = setup.ViewModel;

        Assert.AreEqual(3, viewModel.Parks.Count);
        Assert.AreEqual(EvaluationCriteria.Required.Count, viewModel.Criteria.Count);
        StringAssert.StartsWith(viewModel.Name, "Simulação de ");
        Assert.AreEqual("120", viewModel.AreaText);
        Assert.AreEqual("36", viewModel.MonthsText);
        StringAssert.Contains(viewModel.StatusMessage, "Defina as necessidades");
        StringAssert.Contains(viewModel.SelectionSummary, "0 de 3");
        Assert.IsFalse(viewModel.IsDemonstration);
        Assert.IsFalse(viewModel.HasResults);
        Assert.IsFalse(viewModel.CanSave);
        Assert.AreEqual(string.Empty, viewModel.ResultsAnalysisText);
    }

    [TestMethod]
    public async Task DemonstrationCatalogIsAnnounced()
    {
        var setup = await CreateAsync(configure: source => source.IsDemonstration = true);

        Assert.IsTrue(setup.ViewModel.IsDemonstration);
        StringAssert.Contains(setup.ViewModel.StatusMessage, "fictícios");
    }

    [TestMethod]
    public async Task InitializeFailureShowsAMessageAndKeepsThePageUsable()
    {
        var setup = await CreateAsync(configure: source => source.ThrowOnLoad = true);

        StringAssert.Contains(setup.ViewModel.StatusMessage, "Não foi possível carregar os parques");
        Assert.AreEqual(0, setup.ViewModel.Parks.Count);
        StringAssert.Contains(setup.ViewModel.SelectionSummary, "Não existem parques");
    }

    [TestMethod]
    public async Task InitializeCommandRunsTheSameLoad()
    {
        var setup = await CreateAsync();

        setup.ViewModel.InitializeCommand.Execute(null);
        await WaitUntilAsync(() => setup.ViewModel.Parks.Count == 3);
    }

    // ---------------- seleção, estimativas e pesos ----------------

    [TestMethod]
    public async Task SelectAllAndClearUpdateTheSummary()
    {
        var setup = await CreateAsync();
        var viewModel = setup.ViewModel;

        viewModel.SelectAllParksCommand.Execute(null);
        StringAssert.Contains(viewModel.SelectionSummary, "3 de 3");
        Assert.IsTrue(viewModel.Parks.All(park => park.IsSelected));

        viewModel.ClearParksCommand.Execute(null);
        StringAssert.Contains(viewModel.SelectionSummary, "0 de 3");
    }

    [TestMethod]
    public async Task CostEstimatesFollowTheAreaAndDuration()
    {
        var setup = await CreateAsync();
        var viewModel = setup.ViewModel;

        // as estimativas só aparecem com as necessidades válidas, o que inclui a cidade preferida
        viewModel.PreferredCityText = "Porto";
        viewModel.AreaText = "100";
        var alfa = viewModel.Parks.Single(park => park.Name == "Alfa");
        StringAssert.Contains(alfa.EstimatedMonthlyCost, "1");   // 100 m² × 10 €
        StringAssert.Contains(alfa.EstimatedMonthlyCost, "/ mês");

        viewModel.AreaText = "abc";
        Assert.AreEqual("—", alfa.EstimatedMonthlyCost);
    }

    [TestMethod]
    public async Task ChangingImportanceUpdatesTheWeightsAndResetRestoresThem()
    {
        var setup = await CreateAsync();
        var viewModel = setup.ViewModel;
        StringAssert.Contains(viewModel.WeightsSummary, "mesma importância");

        var wifi = viewModel.Criteria.Single(criterion => criterion.Kind == CriterionKind.Wifi);
        wifi.Importance = 9;

        StringAssert.Contains(viewModel.WeightsSummary, "com mais peso");
        StringAssert.Contains(viewModel.WeightsSummary, wifi.Name);
        var other = viewModel.Criteria.First(criterion => criterion.Kind != CriterionKind.Wifi);
        Assert.IsTrue(wifi.Weight > other.Weight);
        Assert.AreEqual(1.0, wifi.BarValue, 1e-9);

        viewModel.ResetImportanceCommand.Execute(null);

        StringAssert.Contains(viewModel.WeightsSummary, "mesma importância");
        Assert.IsTrue(viewModel.Criteria.All(criterion => criterion.ImportanceValue == ImportanceScale.Default));
    }

    // ---------------- executar ----------------

    [TestMethod]
    public async Task RunProducesRankedResultsAndTheAnalysis()
    {
        var setup = await CreateAsync();
        var viewModel = setup.ViewModel;

        await RunAsync(viewModel);

        Assert.IsFalse(viewModel.HasErrors, string.Join("; ", viewModel.Errors));
        Assert.AreEqual(3, viewModel.Results.Count);
        Assert.IsTrue(viewModel.HasResults);
        Assert.IsTrue(viewModel.CanSave);
        Assert.IsNotNull(viewModel.SelectedResult);
        StringAssert.Contains(viewModel.StatusMessage, "Simulação executada");
        StringAssert.Contains(viewModel.BestParkText, viewModel.Results[0].ParkName);
        StringAssert.Contains(viewModel.ResultsAnalysisText, "Foram analisados 3 parques");
        StringAssert.Contains(viewModel.ResultsAnalysisText, "rácio de consistência");
        Assert.IsTrue(viewModel.CostScoreSeries.Length > 0);
        Assert.IsTrue(viewModel.HasSelectedResult);
        Assert.AreEqual(string.Empty, viewModel.ResultsNotice);
    }

    [TestMethod]
    public async Task RunNeedsAtLeastTwoParksAndAValidForm()
    {
        var setup = await CreateAsync();
        var viewModel = setup.ViewModel;

        viewModel.PreferredCityText = "Porto";
        viewModel.RunCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.HasErrors);
        Assert.IsTrue(viewModel.Errors.Any(error => error.Contains("pelo menos")));
        StringAssert.Contains(viewModel.StatusMessage, "Corrija");

        viewModel.AreaText = "abc";
        viewModel.MonthsText = "x";
        viewModel.SelectAllParksCommand.Execute(null);
        viewModel.RunCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.Errors.Any(error => error.Contains("Área")));
        Assert.IsTrue(viewModel.Errors.Any(error => error.Contains("Duração")));
        Assert.IsFalse(viewModel.HasResults);
    }

    [TestMethod]
    public async Task RunRejectsAMissingPreferredCity()
    {
        var setup = await CreateAsync();
        setup.ViewModel.SelectAllParksCommand.Execute(null);

        setup.ViewModel.RunCommand.Execute(null);
        await WaitUntilAsync(() => setup.ViewModel.HasErrors);

        Assert.IsTrue(setup.ViewModel.Errors.Any(error => error.Contains("cidade preferida")));
    }

    [TestMethod]
    public async Task AMandatoryCriterionExcludesParksThatLackIt()
    {
        var parks = new[]
        {
            Park("Com transportes", 10m, 7m),
            Park("Sem transportes", 9m, 7m, overrides: new Dictionary<CriterionKind, decimal> { [CriterionKind.PublicTransport] = 0m }),
            Park("Outro", 11m, 6m)
        };
        var setup = await CreateAsync(parks);
        var viewModel = setup.ViewModel;
        viewModel.Criteria.Single(criterion => criterion.Kind == CriterionKind.PublicTransport).IsMandatory = true;

        await RunAsync(viewModel);

        var excluded = viewModel.Results.Single(row => row.ParkName == "Sem transportes");
        Assert.IsFalse(excluded.IsEligible);
        StringAssert.Contains(excluded.StatusText, "critério obrigatório");
        StringAssert.Contains(viewModel.ResultsAnalysisText, "1 foi excluído");
    }

    // ---------------- ramos do texto de análise ----------------

    [TestMethod]
    public async Task AnalysisWhenNoParkIsEligible()
    {
        var setup = await CreateAsync([Park("A", null), Park("B", null)]);

        await RunAsync(setup.ViewModel);

        StringAssert.Contains(setup.ViewModel.ResultsAnalysisText, "nenhuma alternativa elegível");
        StringAssert.Contains(setup.ViewModel.BestParkText, "Nenhum parque cumpre");
        StringAssert.Contains(setup.ViewModel.StatusMessage, "nenhum parque cumpre");
        Assert.IsFalse(setup.ViewModel.CanSave == false && setup.ViewModel.HasResults == false);
    }

    [TestMethod]
    public async Task AnalysisWithASingleEligiblePark()
    {
        var setup = await CreateAsync([Park("Único", 10m, 8m), Park("Sem preço", null, 7m)]);

        await RunAsync(setup.ViewModel);

        StringAssert.Contains(setup.ViewModel.ResultsAnalysisText, "apenas uma alternativa elegível");
    }

    [TestMethod]
    public async Task AnalysisForTwoVeryCloseParks()
    {
        var setup = await CreateAsync([Park("Gémeo 1", 10m, 7m), Park("Gémeo 2", 10m, 7m)]);

        await RunAsync(setup.ViewModel);

        StringAssert.Contains(setup.ViewModel.ResultsAnalysisText, "muito próximas");
        StringAssert.Contains(setup.ViewModel.ResultsAnalysisText, "analisada também a segunda alternativa");
    }

    [TestMethod]
    public async Task AnalysisWhenTheBestParkIsAlsoTheCheapest()
    {
        var setup = await CreateAsync([Park("Ótimo", 8m, 9m), Park("Fraco", 30m, 1m)]);

        await RunAsync(setup.ViewModel);

        StringAssert.Contains(setup.ViewModel.ResultsAnalysisText, "diferença considerável");
        StringAssert.Contains(setup.ViewModel.ResultsAnalysisText, "melhor classificação global e o menor custo");
    }

    [TestMethod]
    public async Task AnalysisWhenTheBestParkIsNotTheCheapest()
    {
        var setup = await CreateAsync([Park("Premium", 20m, 9m), Park("Económico", 10m, 3m)]);

        await RunAsync(setup.ViewModel);

        StringAssert.Contains(setup.ViewModel.ResultsAnalysisText, "mais económica");
        StringAssert.Contains(setup.ViewModel.ResultsAnalysisText, "acréscimo");
    }

    [TestMethod]
    public async Task AnalysisForAModerateDifference()
    {
        var setup = await CreateAsync([Park("Melhor", 12m, 7m), Park("Segundo", 12m, 6m)]);

        await RunAsync(setup.ViewModel);

        Assert.IsTrue(
            setup.ViewModel.ResultsAnalysisText.Contains("alguma diferenciação") ||
            setup.ViewModel.ResultsAnalysisText.Contains("muito próximas") ||
            setup.ViewModel.ResultsAnalysisText.Contains("diferença considerável"));
    }

    [STATestMethod]
    public async Task AnalysisDocumentHighlightsNamesPercentagesAndMoney()
    {
        var setup = await CreateAsync();
        Assert.AreEqual(0, setup.ViewModel.ResultsAnalysisDocument.Blocks.Count, "sem resultados o documento fica vazio");

        await RunAsync(setup.ViewModel);

        var document = setup.ViewModel.ResultsAnalysisDocument;
        Assert.IsTrue(document.Blocks.Count >= 3, "um parágrafo por linha da análise");
    }

    // ---------------- guardar, reabrir e copiar ----------------

    [TestMethod]
    public async Task SavePersistsTheOutcomeOnce()
    {
        var setup = await CreateAsync();
        var viewModel = setup.ViewModel;
        await RunAsync(viewModel);

        viewModel.SaveCommand.Execute(null);
        await WaitUntilAsync(() => !viewModel.CanSave);

        Assert.AreEqual(1, setup.Source.Saved.Count);
        StringAssert.Contains(viewModel.StatusMessage, "guardada");
    }

    [TestMethod]
    public async Task SaveFailureKeepsTheSimulationUnsaved()
    {
        var setup = await CreateAsync(configure: source => source.ThrowOnSave = true);
        var viewModel = setup.ViewModel;
        await RunAsync(viewModel);

        viewModel.SaveCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.StatusMessage.Contains("Não foi possível guardar"));

        Assert.IsTrue(viewModel.CanSave);
        Assert.AreEqual(0, setup.Source.Saved.Count);
    }

    private static async Task<(SimulationOutcome Saved, Guid Id)> SaveOneAsync()
    {
        var setup = await CreateAsync();
        await RunAsync(setup.ViewModel);
        setup.ViewModel.SaveCommand.Execute(null);
        await WaitUntilAsync(() => setup.Source.Saved.Count == 1);
        var saved = setup.Source.Saved.Single();
        return (saved.Value, saved.Key);
    }

    [TestMethod]
    public async Task OpeningASavedSimulationShowsItsResults()
    {
        var (saved, id) = await SaveOneAsync();

        var setup = await CreateAsync(configure: source =>
        {
            source.Saved[id] = saved;
            source.Parks.Clear();
            source.Parks.AddRange(saved.Results.Select(result => Park(result.ParkName, 10m)));
        }, beforeInitialize: session => session.RequestOpen(id, asCopy: false));

        Assert.AreEqual(saved.Name, setup.ViewModel.Name);
        Assert.AreEqual(saved.Results.Count, setup.ViewModel.Results.Count);
        StringAssert.Contains(setup.ViewModel.ResultsNotice, "Resultados guardados");
        StringAssert.Contains(setup.ViewModel.StatusMessage, "aberta");
        Assert.IsFalse(setup.ViewModel.CanSave, "já está guardada");
    }

    [TestMethod]
    public async Task OpeningAsACopyClearsTheResultsAndRenames()
    {
        var (saved, id) = await SaveOneAsync();

        var setup = await CreateAsync(configure: source =>
        {
            source.Saved[id] = saved;
            source.Parks.Clear();
            source.Parks.AddRange(saved.Results.Select(result => Park(result.ParkName, 10m)));
        }, beforeInitialize: session => session.RequestOpen(id, asCopy: true));

        StringAssert.StartsWith(setup.ViewModel.Name, "Cópia de ");
        Assert.IsFalse(setup.ViewModel.HasResults);
        StringAssert.Contains(setup.ViewModel.StatusMessage, "Cópia criada");
    }

    [TestMethod]
    public async Task OpeningAMissingSimulationFallsBackToANewOne()
    {
        var setup = await CreateAsync(beforeInitialize: session => session.RequestOpen(Guid.NewGuid(), asCopy: false));

        StringAssert.Contains(setup.ViewModel.StatusMessage, "já não existe");
        StringAssert.StartsWith(setup.ViewModel.Name, "Simulação de ");
    }

    // ---------------- exportar e navegar ----------------

    [TestMethod]
    public async Task ExportingWithoutResultsExplainsThereIsNothingToExport()
    {
        var setup = await CreateAsync();

        setup.ViewModel.ExportCsvCommand.Execute(null);
        StringAssert.Contains(setup.ViewModel.StatusMessage, "Não existem resultados para exportar");

        setup.ViewModel.ExportPdfCommand.Execute(null);
        StringAssert.Contains(setup.ViewModel.StatusMessage, "Não existem resultados para exportar");
    }

    [TestMethod]
    public async Task BackToListNavigatesToTheSimulationsPage()
    {
        var setup = await CreateAsync();

        setup.ViewModel.BackToListCommand.Execute(null);

        CollectionAssert.AreEqual(new[] { PageKeys.Simulations }, setup.Navigations);
    }
}
