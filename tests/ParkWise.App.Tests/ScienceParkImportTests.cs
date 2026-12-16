using Microsoft.VisualStudio.TestTools.UnitTesting;
using ParkWise.App.Navigation;
using ParkWise.App.ViewModels;
using ParkWise.Application.ScienceParks;
using System.IO;

namespace ParkWise.App.Tests;

[TestClass]
public sealed class ScienceParkImportTests
{
    [TestMethod]
    public async Task WithoutImporterExplainsThatSqlServerIsNeeded()
    {
        var viewModel = Create(importer: null, pickFile: () => "ignorado.xml", out _, out _);

        viewModel.ImportXmlCommand.Execute(null);
        await WaitUntilAsync(() => viewModel.HasImportMessage);

        StringAssert.Contains(viewModel.ImportMessage, "SQL Server");
    }

    [TestMethod]
    public async Task CancellingTheFilePickerDoesNothing()
    {
        var viewModel = Create(new FakeImporter(new ScienceParkImportResult(1, 0, [])), () => null, out var importer, out _);

        viewModel.ImportXmlCommand.Execute(null);
        await Task.Delay(100);

        Assert.AreEqual(0, importer!.Calls);
        Assert.IsFalse(viewModel.HasImportMessage);
    }

    [TestMethod]
    public async Task SuccessfulImportReloadsTheCatalogAndReportsCounts()
    {
        var path = Path.GetTempFileName();
        try
        {
            var viewModel = Create(new FakeImporter(new ScienceParkImportResult(2, 1, [])), () => path, out var importer, out var catalog);

            viewModel.ImportXmlCommand.Execute(null);
            await WaitUntilAsync(() => viewModel.ImportMessage.StartsWith("Importação concluída", StringComparison.Ordinal));

            Assert.AreEqual(1, importer!.Calls);
            Assert.AreEqual(1, catalog.LoadCount);
            StringAssert.Contains(viewModel.ImportMessage, "2 parque(s) criado(s)");
            StringAssert.Contains(viewModel.ImportMessage, "1 atualizado(s)");
        }
        finally { File.Delete(path); }
    }

    [TestMethod]
    public async Task FailedImportShowsErrorsAndDoesNotReload()
    {
        var path = Path.GetTempFileName();
        try
        {
            var errors = new[] { "Linha 4: valor inválido." };
            var viewModel = Create(new FakeImporter(new ScienceParkImportResult(0, 0, errors)), () => path, out _, out var catalog);

            viewModel.ImportXmlCommand.Execute(null);
            await WaitUntilAsync(() => viewModel.ImportMessage.StartsWith("Importação cancelada", StringComparison.Ordinal));

            StringAssert.Contains(viewModel.ImportMessage, "Linha 4");
            Assert.AreEqual(0, catalog.LoadCount);
        }
        finally { File.Delete(path); }
    }

    private static ScienceParkSearchViewModel Create(
        FakeImporter? importer, Func<string?> pickFile, out FakeImporter? importerOut, out FakeCatalog catalog)
    {
        importerOut = importer;
        catalog = new FakeCatalog();
        return new ScienceParkSearchViewModel(
            catalog, new ScienceParkSelection(), new ScienceParkPageState(), new FakeNavigation(), importer, pickFile);
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 100 && !condition(); attempt++) await Task.Delay(20);
        Assert.IsTrue(condition(), "A operação não terminou a tempo.");
    }

    private sealed class FakeImporter(ScienceParkImportResult result) : IScienceParkImporter
    {
        public int Calls { get; private set; }

        public Task<ScienceParkImportResult> ImportXmlAsync(Stream xml, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(result);
        }
    }

    private sealed class FakeCatalog : IScienceParkCatalog
    {
        public int LoadCount { get; private set; }

        public Task<ScienceParkCatalogData> LoadAsync(CancellationToken cancellationToken = default)
        {
            LoadCount++;
            return Task.FromResult(new ScienceParkCatalogData([], false));
        }
    }

    private sealed class FakeNavigation : IPageNavigation
    {
        public void NavigateTo(string key) { }
    }
}
