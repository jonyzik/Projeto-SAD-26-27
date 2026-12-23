using Microsoft.VisualStudio.TestTools.UnitTesting;
using ParkWise.App.Navigation;
using ParkWise.App.ViewModels;
using ParkWise.Application.ScienceParks;
using ParkWise.Core.Enums;

namespace ParkWise.App.Tests;

[TestClass]
public sealed class ScienceParkFormTests
{
    [TestMethod]
    public async Task WithoutServiceExplainsThatSqlServerIsNeeded()
    {
        var form = Create(null, out _, out _);

        await form.LoadAsync();
        StringAssert.Contains(form.StatusMessage, "SQL Server");

        form.SaveCommand.Execute(null);
        await WaitUntilAsync(() => form.HasValidationMessage);
        StringAssert.Contains(form.ValidationMessage, "SQL Server");
    }

    [TestMethod]
    public async Task InvalidNumbersAndMissingDistrictAreReportedWithoutCallingTheService()
    {
        var service = new FakeService();
        var form = Create(service, out _, out _);
        await form.LoadAsync();
        form.Name = "Parque Teste";
        form.City = "Oeiras";
        form.PriceText = "abc";

        form.SaveCommand.Execute(null);
        await WaitUntilAsync(() => form.HasValidationMessage);

        StringAssert.Contains(form.ValidationMessage, "Escolha o distrito");
        StringAssert.Contains(form.ValidationMessage, "preço mensal");
        StringAssert.Contains(form.ValidationMessage, "pontuação");
        Assert.AreEqual(0, service.CreateCalls);
    }

    [TestMethod]
    public async Task ValidNewParkIsCreatedAndOpensItsDetails()
    {
        var id = Guid.NewGuid();
        var service = new FakeService { SaveResult = ScienceParkSaveResult.Success(id) };
        var form = Create(service, out var navigation, out var state);
        await form.LoadAsync();
        FillValid(form);

        form.SaveCommand.Execute(null);
        await WaitUntilAsync(() => navigation.Keys.Count > 0);

        Assert.AreEqual(1, service.CreateCalls);
        Assert.AreEqual("Parque Teste", service.LastInput!.Name);
        Assert.AreEqual("Lisboa", service.LastInput.District);
        Assert.AreEqual(12.5m, service.LastInput.MonthlyRentPerSquareMetre);
        Assert.AreEqual(8, service.LastInput.Scores.Count);
        Assert.AreEqual(0m, service.LastInput.Scores[CriterionKind.Wifi]);
        Assert.AreEqual(PageKeys.ScienceParkDetails, navigation.Keys[^1]);
        Assert.AreEqual(id, state.DetailParkId);
        Assert.IsNull(state.EditParkId);
        Assert.IsFalse(form.IsEditing);
    }

    [TestMethod]
    public async Task ServiceErrorsAreShownAndTheFormStays()
    {
        var service = new FakeService { SaveResult = ScienceParkSaveResult.Failure(["Já existe um parque com este nome."]) };
        var form = Create(service, out var navigation, out _);
        await form.LoadAsync();
        FillValid(form);

        form.SaveCommand.Execute(null);
        await WaitUntilAsync(() => form.HasValidationMessage);

        StringAssert.Contains(form.ValidationMessage, "Já existe um parque com este nome.");
        Assert.AreEqual(0, navigation.Keys.Count);
    }

    [TestMethod]
    public async Task EditingLoadsTheParkAndUpdatesIt()
    {
        var id = Guid.NewGuid();
        var scores = ScienceParkInputValidator.ScoredCriteria.ToDictionary(kind => kind, _ => 7m);
        var service = new FakeService
        {
            Details = new ScienceParkDetails(id, "TagusPark", "Lisboa", "Oeiras", "Av. Exemplo", "Descrição", 15.5m, scores, DateTime.UtcNow),
            SaveResult = ScienceParkSaveResult.Success(id)
        };
        var form = Create(service, out var navigation, out var state);
        state.EditParkId = id;

        await form.LoadAsync();

        Assert.IsTrue(form.IsEditing);
        Assert.AreEqual("Editar parque", form.Heading);
        Assert.AreEqual("TagusPark", form.Name);
        Assert.AreEqual("Lisboa", form.District);
        Assert.AreEqual("15,5", form.PriceText);
        Assert.IsTrue(form.Scores.All(field => field.Text == "7"));

        form.City = "Cascais";
        form.SaveCommand.Execute(null);
        await WaitUntilAsync(() => navigation.Keys.Count > 0);

        Assert.AreEqual(1, service.UpdateCalls);
        Assert.AreEqual(id, service.UpdatedId);
        Assert.AreEqual("Cascais", service.LastInput!.City);
        Assert.AreEqual(0, service.CreateCalls);
    }

    [TestMethod]
    public async Task CancelGoesBackToTheDetailsWhenEditingAndToTheSearchWhenNew()
    {
        var id = Guid.NewGuid();
        var service = new FakeService
        {
            Details = new ScienceParkDetails(id, "P", "Porto", "Porto", null, null, 10m,
                ScienceParkInputValidator.ScoredCriteria.ToDictionary(kind => kind, _ => 5m), DateTime.UtcNow)
        };
        var form = Create(service, out var navigation, out var state);

        await form.LoadAsync();
        form.CancelCommand.Execute(null);
        Assert.AreEqual(PageKeys.ScienceParks, navigation.Keys[^1]);

        state.EditParkId = id;
        await form.LoadAsync();
        form.CancelCommand.Execute(null);
        Assert.AreEqual(PageKeys.ScienceParkDetails, navigation.Keys[^1]);
        Assert.AreEqual(id, state.DetailParkId);
    }

    private static void FillValid(ScienceParkFormViewModel form)
    {
        form.Name = "Parque Teste";
        form.District = "Lisboa";
        form.City = "Oeiras";
        form.PriceText = "12,5";
        foreach (var field in form.Scores) field.Text = field.Kind == CriterionKind.Wifi ? "0" : "6";
    }

    private static ScienceParkFormViewModel Create(
        FakeService? service, out FakeNavigation navigation, out ScienceParkPageState state)
    {
        navigation = new FakeNavigation();
        state = new ScienceParkPageState();
        return new ScienceParkFormViewModel(state, navigation, service);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 100 && !condition(); attempt++) await Task.Delay(20);
        Assert.IsTrue(condition(), "A operação não terminou a tempo.");
    }

    private sealed class FakeNavigation : IPageNavigation
    {
        public List<string> Keys { get; } = [];
        public void NavigateTo(string key) => Keys.Add(key);
    }

    private sealed class FakeService : IScienceParkService
    {
        public ScienceParkDetails? Details { get; init; }
        public ScienceParkSaveResult SaveResult { get; init; } = ScienceParkSaveResult.Success(Guid.NewGuid());
        public int CreateCalls { get; private set; }
        public int UpdateCalls { get; private set; }
        public Guid? UpdatedId { get; private set; }
        public ScienceParkInput? LastInput { get; private set; }

        public Task<ScienceParkDetails?> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(Details);

        public Task<ScienceParkSaveResult> CreateAsync(ScienceParkInput input, CancellationToken cancellationToken = default)
        {
            CreateCalls++;
            LastInput = input;
            return Task.FromResult(SaveResult);
        }

        public Task<ScienceParkSaveResult> UpdateAsync(Guid id, ScienceParkInput input, CancellationToken cancellationToken = default)
        {
            UpdateCalls++;
            UpdatedId = id;
            LastInput = input;
            return Task.FromResult(SaveResult);
        }
    }
}
