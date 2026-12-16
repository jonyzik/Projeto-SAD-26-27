using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using ParkWise.Application.Abstractions;
using ParkWise.Application.Ahp;
using ParkWise.Application.Dashboard;
using ParkWise.Application.ScienceParks;
using ParkWise.Application.Simulations;
using ParkWise.Core;
using ParkWise.Core.Enums;
using ParkWise.Infrastructure;
using ParkWise.Infrastructure.Dashboard;
using ParkWise.Infrastructure.Identity;
using ParkWise.Infrastructure.Persistence;
using ParkWise.Infrastructure.ScienceParks;
using ParkWise.Infrastructure.Simulations;

namespace ParkWise.Tests;

/// <summary>
/// Base de dados SQLite em memória criada a partir do modelo do EF (com os critérios semeados).
/// Permite exercitar as consultas e a gravação reais da camada Infrastructure sem precisar de SQL Server.
/// </summary>
internal sealed class TestDatabase : IDbContextFactory<ParkWiseDbContext>, IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly DbContextOptions<ParkWiseDbContext> _options;

    public TestDatabase()
    {
        _connection.Open();
        _options = new DbContextOptionsBuilder<ParkWiseDbContext>().UseSqlite(_connection).Options;
        using var context = CreateDbContext();
        context.Database.EnsureCreated();
    }

    public ParkWiseDbContext CreateDbContext() => new(_options);

    public void Dispose() => _connection.Dispose();

    public static ScienceParkInput Input(string name, string city = "Porto", string district = "Porto", decimal rent = 10m,
        decimal score = 6m, double? latitude = null, double? longitude = null) =>
        new(name, district, city, "Rua A", "Descrição", rent,
            ScienceParkInputValidator.ScoredCriteria.ToDictionary(kind => kind, _ => score), latitude, longitude);

    public static string SampleXmlPath()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "database", "parques.xml")))
            directory = directory.Parent;
        if (directory is null) Assert.Inconclusive("database/parques.xml não encontrado a partir da pasta de testes.");
        return Path.Combine(directory.FullName, "database", "parques.xml");
    }
}

[TestClass]
public sealed class EfScienceParkServiceTests
{
    [TestMethod]
    public async Task CreateSavesTheParkWithScoresPriceAndCoordinates()
    {
        using var database = new TestDatabase();
        var service = new EfScienceParkService(database);

        var result = await service.CreateAsync(TestDatabase.Input("Parque Novo", "Oeiras", "Lisboa", 15m, 8m, 38.74, -9.30));

        Assert.IsTrue(result.Succeeded, string.Join("; ", result.Errors));
        var details = await service.GetAsync(result.Id!.Value);
        Assert.IsNotNull(details);
        Assert.AreEqual("Parque Novo", details.Name);
        Assert.AreEqual("Lisboa", details.District);
        Assert.AreEqual("Oeiras", details.City);
        Assert.AreEqual(15m, details.MonthlyRentPerSquareMetre);
        Assert.AreEqual(8, details.Scores.Count, "os 8 critérios pontuados (o preço não conta)");
        Assert.IsTrue(details.Scores.Values.All(score => score == 8m));

        var catalog = await new EfScienceParkCatalog(database).LoadAsync();
        var park = catalog.Parks.Single();
        Assert.IsFalse(catalog.IsDemonstration);
        Assert.AreEqual(38.74, park.Coordinates!.Latitude);
        Assert.AreEqual(-9.30, park.Coordinates.Longitude);
        Assert.IsTrue(park.AvailableServices.Values.All(available => available));
    }

    [TestMethod]
    public async Task CreateRejectsInvalidInputAndDuplicateNames()
    {
        using var database = new TestDatabase();
        var service = new EfScienceParkService(database);

        var invalid = await service.CreateAsync(TestDatabase.Input(" ", rent: 0m));
        Assert.IsFalse(invalid.Succeeded);
        Assert.IsTrue(invalid.Errors.Count >= 2);

        Assert.IsTrue((await service.CreateAsync(TestDatabase.Input("Repetido"))).Succeeded);
        var duplicate = await service.CreateAsync(TestDatabase.Input("Repetido"));

        Assert.IsFalse(duplicate.Succeeded);
        CollectionAssert.Contains(duplicate.Errors.ToList(), "Já existe um parque com este nome.");
    }

    [TestMethod]
    public async Task UpdateChangesTheParkAndKeepsCoordinatesWhenNoneAreGiven()
    {
        using var database = new TestDatabase();
        var service = new EfScienceParkService(database);
        var id = (await service.CreateAsync(TestDatabase.Input("Original", rent: 10m, latitude: 41.1, longitude: -8.6))).Id!.Value;

        var updated = await service.UpdateAsync(id, TestDatabase.Input("Renomeado", "Gaia", "Porto", 12.5m, 9m));

        Assert.IsTrue(updated.Succeeded, string.Join("; ", updated.Errors));
        var details = await service.GetAsync(id);
        Assert.AreEqual("Renomeado", details!.Name);
        Assert.AreEqual(12.5m, details.MonthlyRentPerSquareMetre);
        var catalog = await new EfScienceParkCatalog(database).LoadAsync();
        Assert.AreEqual(41.1, catalog.Parks.Single().Coordinates!.Latitude, "uma edição sem coordenadas não as apaga");
    }

    [TestMethod]
    public async Task UpdateRejectsUnknownParksInvalidDataAndDuplicateNames()
    {
        using var database = new TestDatabase();
        var service = new EfScienceParkService(database);
        var first = (await service.CreateAsync(TestDatabase.Input("Um"))).Id!.Value;
        await service.CreateAsync(TestDatabase.Input("Dois"));

        var unknown = await service.UpdateAsync(Guid.NewGuid(), TestDatabase.Input("X"));
        var invalid = await service.UpdateAsync(first, TestDatabase.Input("Um", district: "Narnia"));
        var duplicate = await service.UpdateAsync(first, TestDatabase.Input("Dois"));

        CollectionAssert.Contains(unknown.Errors.ToList(), "Parque não encontrado.");
        Assert.IsFalse(invalid.Succeeded);
        CollectionAssert.Contains(duplicate.Errors.ToList(), "Já existe outro parque com este nome.");
        Assert.IsNull(await service.GetAsync(Guid.NewGuid()));
    }

    [TestMethod]
    public async Task ImportCreatesTheSampleParksThenUpdatesThem()
    {
        using var database = new TestDatabase();
        var service = new EfScienceParkService(database);

        await using (var stream = File.OpenRead(TestDatabase.SampleXmlPath()))
        {
            var first = await service.ImportXmlAsync(stream);
            Assert.IsTrue(first.Succeeded, string.Join("; ", first.Errors));
            Assert.AreEqual(10, first.Created);
            Assert.AreEqual(0, first.Updated);
        }
        await using (var stream = File.OpenRead(TestDatabase.SampleXmlPath()))
        {
            var second = await service.ImportXmlAsync(stream);
            Assert.AreEqual(0, second.Created);
            Assert.AreEqual(10, second.Updated);
        }

        var catalog = await new EfScienceParkCatalog(database).LoadAsync();
        Assert.AreEqual(10, catalog.Parks.Count, "reimportar não duplica");
        Assert.IsTrue(catalog.Parks.All(park => park.Coordinates is { IsValid: true }));
    }

    [TestMethod]
    public async Task ImportWithErrorsSavesNothing()
    {
        using var database = new TestDatabase();
        var service = new EfScienceParkService(database);
        var broken = new MemoryStream(Encoding.UTF8.GetBytes("<parques><parque><nome>X</nome></parque></parques>"));

        var result = await service.ImportXmlAsync(broken);

        Assert.IsFalse(result.Succeeded);
        Assert.AreEqual(0, result.Created);
        Assert.AreEqual(0, (await new EfScienceParkCatalog(database).LoadAsync()).Parks.Count);
    }

    [TestMethod]
    public async Task ImportWithoutCoordinatesDoesNotEraseTheExistingOnes()
    {
        using var database = new TestDatabase();
        var service = new EfScienceParkService(database);
        await using (var stream = File.OpenRead(TestDatabase.SampleXmlPath()))
            await service.ImportXmlAsync(stream);

        var xml = System.Text.RegularExpressions.Regex.Replace(
            await File.ReadAllTextAsync(TestDatabase.SampleXmlPath()),
            @"\s*<latitude>[^<]*</latitude>\s*<longitude>[^<]*</longitude>", string.Empty);
        var result = await service.ImportXmlAsync(new MemoryStream(Encoding.UTF8.GetBytes(xml)));

        Assert.IsTrue(result.Succeeded, string.Join("; ", result.Errors));
        var catalog = await new EfScienceParkCatalog(database).LoadAsync();
        Assert.AreEqual(10, catalog.Parks.Count(park => park.Coordinates is { IsValid: true }));
    }

    [TestMethod]
    public async Task ParksWithoutCoordinatesOrScoresAreReportedAsSuch()
    {
        using var database = new TestDatabase();
        var service = new EfScienceParkService(database);
        await service.CreateAsync(TestDatabase.Input("Sem coordenadas", score: 0m));

        var park = (await new EfScienceParkCatalog(database).LoadAsync()).Parks.Single();

        Assert.IsNull(park.Coordinates);
        Assert.IsTrue(park.AvailableServices.Values.All(available => !available), "pontuação 0 = serviço inexistente");
    }
}

[TestClass]
public sealed class EfSimulationDataSourceTests
{
    private static async Task<(EfSimulationDataSource Source, SimulationService Service)> SeedAsync(TestDatabase database)
    {
        var parks = new EfScienceParkService(database);
        await parks.CreateAsync(TestDatabase.Input("Alfa", "Porto", "Porto", 10m, 8m));
        await parks.CreateAsync(TestDatabase.Input("Beta", "Lisboa", "Lisboa", 15m, 9m));
        await parks.CreateAsync(TestDatabase.Input("Gama", "Porto", "Porto", 8m, 4m));
        var source = new EfSimulationDataSource(database);
        return (source, new SimulationService(source, new EigenvectorAhpEngine(), new AnonymousCurrentUserAccessor()));
    }

    private static async Task<SimulationOutcome> RunAsync(SimulationService service, string name = "Simulação 1",
        IReadOnlyCollection<CriterionKind>? mandatory = null, DateTime? at = null)
    {
        var catalog = await service.GetCandidateParksAsync();
        var request = new SimulationRequest(name, "descrição", new CompanyNeeds(100m, 24, "Porto"),
            catalog.Parks.Select(park => park.Id).ToArray(),
            EvaluationCriteria.Required.ToDictionary(criterion => criterion.Kind, criterion => criterion.Kind == CriterionKind.Wifi ? 9 : 4),
            mandatory ?? []);
        var outcome = new SimulationEngine(new EigenvectorAhpEngine()).Run(request, catalog.Parks, at ?? DateTime.UtcNow);
        return outcome;
    }

    [TestMethod]
    public async Task LoadsTheCandidateParksWithTheirScoresAndPrice()
    {
        using var database = new TestDatabase();
        var (source, _) = await SeedAsync(database);

        var catalog = await source.LoadCandidateParksAsync();

        Assert.IsFalse(catalog.IsDemonstration);
        CollectionAssert.AreEqual(new[] { "Alfa", "Beta", "Gama" }, catalog.Parks.Select(park => park.Name).ToArray());
        var alfa = catalog.Parks[0];
        Assert.AreEqual(10m, alfa.MonthlyRentPerSquareMetre);
        Assert.AreEqual(8m, alfa.Scores[CriterionKind.Wifi]);
    }

    [TestMethod]
    public async Task SaveAndGetRoundTripTheWholeSimulation()
    {
        using var database = new TestDatabase();
        var (source, service) = await SeedAsync(database);
        var outcome = await RunAsync(service, mandatory: [CriterionKind.Wifi]);

        var id = await source.SaveAsync(outcome, userId: null);
        var loaded = await source.GetAsync(id);

        Assert.IsNotNull(loaded);
        Assert.AreEqual(id, loaded.Id);
        Assert.AreEqual(outcome.Name, loaded.Name);
        Assert.AreEqual("descrição", loaded.Description);
        Assert.AreEqual(100m, loaded.Needs.RequiredAreaSquareMetres);
        Assert.AreEqual(24, loaded.Needs.ContractDurationMonths);
        Assert.AreEqual("Porto", loaded.Needs.PreferredCity);
        Assert.AreEqual(EvaluationCriteria.Required.Count, loaded.Weights.Count);
        Assert.AreEqual(9, loaded.Weights.Single(weight => weight.Kind == CriterionKind.Wifi).Importance);
        Assert.IsTrue(loaded.Weights.Single(weight => weight.Kind == CriterionKind.Wifi).IsMandatory);
        Assert.AreEqual(outcome.Results.Count, loaded.Results.Count);
        Assert.AreEqual(outcome.BestResult!.ParkName, loaded.BestResult!.ParkName);
        Assert.AreEqual(outcome.BestResult.Costs!.Monthly, loaded.BestResult.Costs!.Monthly);
        Assert.AreEqual(outcome.Consistency.ConsistencyRatio, loaded.Consistency.ConsistencyRatio);
        Assert.IsFalse(loaded.IsDemonstration);
        Assert.AreEqual(0, loaded.BestResult.Contributions.Count, "as contribuições não são persistidas");
    }

    [TestMethod]
    public async Task SaveKeepsStrengthsWeaknessesAndExclusionReasons()
    {
        using var database = new TestDatabase();
        var (source, service) = await SeedAsync(database);
        // O Gama tem pontuações baixas mas cumpre; o critério obrigatório não exclui ninguém. Forçar uma exclusão:
        await new EfScienceParkService(database).CreateAsync(TestDatabase.Input("Zeta", "Braga", "Braga", 9m, 0m));
        var outcome = await RunAsync(service, mandatory: [CriterionKind.Wifi]);

        var loaded = await source.GetAsync(await source.SaveAsync(outcome, null));

        var excluded = loaded!.Results.Single(result => result.ParkName == "Zeta");
        Assert.IsFalse(excluded.IsEligible);
        Assert.IsNull(excluded.Ranking);
        Assert.IsTrue(excluded.ExclusionReasons.Count > 0);
        var original = outcome.Results.Single(result => result.ParkName == "Alfa");
        var reloaded = loaded.Results.Single(result => result.ParkName == "Alfa");
        CollectionAssert.AreEqual(original.Strengths.ToArray(), reloaded.Strengths.ToArray());
        CollectionAssert.AreEqual(original.Weaknesses.ToArray(), reloaded.Weaknesses.ToArray());
    }

    [TestMethod]
    public async Task ListReturnsTheNewestFirstWithTheBestPark()
    {
        using var database = new TestDatabase();
        var (source, service) = await SeedAsync(database);
        await source.SaveAsync(await RunAsync(service, "Antiga", at: new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)), null);
        await source.SaveAsync(await RunAsync(service, "Recente", at: new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc)), null);

        var list = await source.ListAsync();

        CollectionAssert.AreEqual(new[] { "Recente", "Antiga" }, list.Select(item => item.Name).ToArray());
        Assert.AreEqual(3, list[0].CandidateCount);
        Assert.AreEqual(3, list[0].EligibleCount);
        Assert.IsNotNull(list[0].BestParkName);
        Assert.IsNotNull(list[0].BestParkMonthlyCost);
    }

    [TestMethod]
    public async Task DeleteRemovesTheSimulationOnlyOnce()
    {
        using var database = new TestDatabase();
        var (source, service) = await SeedAsync(database);
        var id = await source.SaveAsync(await RunAsync(service), null);

        Assert.IsTrue(await source.DeleteAsync(id));
        Assert.IsFalse(await source.DeleteAsync(id));
        Assert.IsNull(await source.GetAsync(id));
        Assert.IsNull(await source.GetAsync(Guid.NewGuid()));
        Assert.AreEqual(0, (await source.ListAsync()).Count);
    }

    [TestMethod]
    public async Task OldSimulationsWithoutImportanceGetItRebuiltFromTheWeights()
    {
        using var database = new TestDatabase();
        var (source, service) = await SeedAsync(database);
        var id = await source.SaveAsync(await RunAsync(service), null);
        await using (var context = database.CreateDbContext())
            await context.Database.ExecuteSqlRawAsync("UPDATE SimulationCriterionWeights SET Importance = 0");

        var loaded = await source.GetAsync(id);

        Assert.IsTrue(loaded!.Weights.All(weight => ImportanceScale.IsValid(weight.Importance)));
        Assert.IsTrue(loaded.Weights.Single(weight => weight.Kind == CriterionKind.Wifi).Importance >=
                      loaded.Weights.Where(weight => weight.Kind != CriterionKind.Wifi).Max(weight => weight.Importance));
    }

    [TestMethod]
    public async Task SaveFailsClearlyWhenTheCriteriaAreMissing()
    {
        using var database = new TestDatabase();
        var source = new EfSimulationDataSource(database);
        var parks = new List<CandidatePark> { SimulationTestData.Park("A", 10m), SimulationTestData.Park("B", 12m) };
        var outcome = new SimulationEngine(new EigenvectorAhpEngine()).Run(
            SimulationTestData.Request(parks), parks, DateTime.UtcNow);
        await using (var context = database.CreateDbContext())
            await context.EvaluationCriteria.ExecuteDeleteAsync();

        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => source.SaveAsync(outcome, null));

        StringAssert.Contains(exception.Message, "migrações");
    }

    [TestMethod]
    public async Task SaveRejectsANullOutcome()
    {
        using var database = new TestDatabase();

        await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => new EfSimulationDataSource(database).SaveAsync(null!, null));
    }
}

[TestClass]
public sealed class EfDashboardDataSourceTests
{
    [TestMethod]
    public async Task LoadsParksAndSimulationsWithTheEvaluatedCriteriaCount()
    {
        using var database = new TestDatabase();
        await new EfScienceParkService(database).CreateAsync(TestDatabase.Input("Alfa", rent: 10m, score: 7m));
        var source = new EfSimulationDataSource(database);
        var service = new SimulationService(source, new EigenvectorAhpEngine(), new AnonymousCurrentUserAccessor());
        await new EfScienceParkService(database).CreateAsync(TestDatabase.Input("Beta", rent: 12m, score: 5m));
        var catalog = await service.GetCandidateParksAsync();
        var outcome = new SimulationEngine(new EigenvectorAhpEngine()).Run(
            SimulationTestData.Request(catalog.Parks), catalog.Parks, DateTime.UtcNow);
        await source.SaveAsync(outcome, null);

        var data = await new EfDashboardDataSource(database).LoadAsync();

        Assert.IsFalse(data.IsDemonstration);
        Assert.AreEqual(2, data.Parks.Count);
        Assert.AreEqual(1, data.Simulations.Count);
        Assert.IsTrue(data.Parks.All(park => park.EvaluatedCriteriaCount == 10), "8 serviços + preço + localização");
    }
}

[TestClass]
public sealed class DemoSourcesAndWiringTests
{
    [TestMethod]
    public async Task DemoSimulationSourceKeepsSimulationsInMemory()
    {
        var source = new DemoSimulationDataSource();
        var catalog = await source.LoadCandidateParksAsync();
        Assert.IsTrue(catalog.IsDemonstration);
        Assert.AreEqual(6, catalog.Parks.Count);
        var outcome = new SimulationEngine(new EigenvectorAhpEngine()).Run(
            SimulationTestData.Request(catalog.Parks), catalog.Parks, DateTime.UtcNow, isDemonstration: true);

        var id = await source.SaveAsync(outcome, null);

        Assert.AreEqual(1, (await source.ListAsync()).Count);
        Assert.AreEqual(id, (await source.GetAsync(id))!.Id);
        Assert.IsTrue(await source.DeleteAsync(id));
        Assert.IsFalse(await source.DeleteAsync(id));
        Assert.IsNull(await source.GetAsync(id));
    }

    [TestMethod]
    public async Task DemoSourcesHonourCancellation()
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var source = new DemoSimulationDataSource();

        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => source.LoadCandidateParksAsync(cancelled.Token));
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => source.ListAsync(cancelled.Token));
        await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => new DemoDashboardDataSource().LoadAsync(cancelled.Token));
    }

    [TestMethod]
    public async Task DemoDashboardSourceReturnsFictionalData()
    {
        var data = await new DemoDashboardDataSource().LoadAsync();

        Assert.IsTrue(data.IsDemonstration);
        Assert.AreEqual(4, data.Parks.Count);
        Assert.AreEqual(2, data.Simulations.Count);
    }

    [TestMethod]
    public void AnonymousAccessorHasNoUser() => Assert.IsNull(new AnonymousCurrentUserAccessor().CurrentUserId);

    [TestMethod]
    public void DesignTimeFactoryBuildsAContextWithoutConnecting()
    {
        using var context = new ParkWiseDbContextFactory().CreateDbContext([]);

        StringAssert.Contains(context.Database.ProviderName!, "SqlServer");
    }

    [TestMethod]
    public void WithAConnectionStringTheEfImplementationsAreRegistered()
    {
        var services = new ServiceCollection();
        services.AddParkWiseInfrastructure("Server=localhost;Database=Teste;Trusted_Connection=True;");
        using var provider = services.BuildServiceProvider();

        Assert.IsInstanceOfType<EfSimulationDataSource>(provider.GetRequiredService<ISimulationDataSource>());
        Assert.IsInstanceOfType<EfDashboardDataSource>(provider.GetRequiredService<IDashboardDataSource>());
        Assert.IsInstanceOfType<EfScienceParkCatalog>(provider.GetRequiredService<IScienceParkCatalog>());
        Assert.IsNotNull(provider.GetRequiredService<IScienceParkService>());
        Assert.IsNotNull(provider.GetRequiredService<IScienceParkImporter>());
        Assert.IsNotNull(provider.GetRequiredService<ISimulationService>());
        Assert.IsInstanceOfType<EigenvectorAhpEngine>(provider.GetRequiredService<IAhpEngine>());
        Assert.IsInstanceOfType<AnonymousCurrentUserAccessor>(provider.GetRequiredService<ICurrentUserAccessor>());
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void WithoutAConnectionStringTheDemoImplementationsAreRegistered(string? connection)
    {
        var services = new ServiceCollection();
        services.AddParkWiseInfrastructure(connection);
        using var provider = services.BuildServiceProvider();

        Assert.IsInstanceOfType<DemoSimulationDataSource>(provider.GetRequiredService<ISimulationDataSource>());
        Assert.IsInstanceOfType<DemoDashboardDataSource>(provider.GetRequiredService<IDashboardDataSource>());
        Assert.IsNotNull(provider.GetRequiredService<ISimulationService>());
        Assert.IsNull(provider.GetService<IScienceParkImporter>(), "sem base de dados não há importador");
    }
}
