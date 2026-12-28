using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Input;
using ParkWise.App.Navigation;
using ParkWise.Application.ScienceParks;
using ParkWise.Core;
using ParkWise.Core.Enums;

namespace ParkWise.App.ViewModels;

public sealed class ScienceParkSearchViewModel : ViewModelBase
{
    private static readonly CultureInfo PortugueseCulture = CultureInfo.GetCultureInfo("pt-PT");
    private readonly IScienceParkCatalog _catalog;
    private readonly ScienceParkSelection _selection;
    private readonly ScienceParkPageState _pageState;
    private readonly IPageNavigation _navigation;
    private readonly IScienceParkImporter? _importer;
    private readonly Func<string?> _pickXmlFile;
    private IReadOnlyList<SciencePark> _allParks = [];
    private IReadOnlyList<ScienceParkCardViewModel> _results = [];
    private string _nameQuery = string.Empty;
    private string _locationQuery = string.Empty;
    private string _minimumPrice = string.Empty;
    private string _maximumPrice = string.Empty;
    private string _statusMessage = "A carregar parques...";
    private string _filterMessage = string.Empty;
    private string _importMessage = string.Empty;

    // O importador só existe com SQL Server configurado; em modo de demonstração fica null.
    public ScienceParkSearchViewModel(
        IScienceParkCatalog catalog,
        ScienceParkSelection selection,
        ScienceParkPageState pageState,
        IPageNavigation navigation,
        IScienceParkImporter? importer = null,
        Func<string?>? pickXmlFile = null)
    {
        _importer = importer;
        _pickXmlFile = pickXmlFile ?? Dialogs.PickXmlFile;
        _catalog = catalog;
        _selection = selection;
        _pageState = pageState;
        _navigation = navigation;
        ServiceFilters = EvaluationCriteria.Required
            .Where(criterion => criterion.Kind != CriterionKind.CompetitiveRentPerSquareMetre &&
                criterion.Kind != CriterionKind.GeographicLocation)
            .Select(criterion => new ServiceFilterViewModel(criterion.Kind, criterion.Name, ApplyFilters))
            .ToArray();
        RefreshCommand = new AsyncRelayCommand(LoadAsync, exception =>
        {
            Trace.TraceError($"Science park refresh command failed: {exception}");
            _allParks = [];
            Results = [];
            StatusMessage = $"Falha ao carregar parques. Atualize para tentar de novo.";
        });
        ImportXmlCommand = new AsyncRelayCommand(ImportXmlAsync, exception =>
        {
            Trace.TraceError($"Science park XML import failed: {exception}");
            ImportMessage = exception is IOException or InvalidOperationException
                ? $"Não foi possível importar: {exception.Message}"
                : "Falha ao importar os parques. Confirme a ligação à base de dados e tente de novo.";
        });
        NewParkCommand = new RelayCommand(_ =>
        {
            _pageState.EditParkId = null;
            _navigation.NavigateTo(PageKeys.ScienceParkForm);
        });
        ClearFiltersCommand = new RelayCommand(_ => ClearFilters());
        ShowDetailsCommand = new RelayCommand(parameter => ShowDetails(parameter as ScienceParkCardViewModel));
        OpenComparisonCommand = new RelayCommand(_ => _navigation.NavigateTo(PageKeys.ScienceParkComparison));
        _selection.Changed += (_, _) => OnPropertyChanged(nameof(SelectedCountText));
    }

    public IReadOnlyList<ServiceFilterViewModel> ServiceFilters { get; }
    public ICommand RefreshCommand { get; }
    public ICommand ImportXmlCommand { get; }
    public ICommand NewParkCommand { get; }
    public ICommand ClearFiltersCommand { get; }
    public ICommand ShowDetailsCommand { get; }
    public ICommand OpenComparisonCommand { get; }

    public string NameQuery
    {
        get => _nameQuery;
        set { if (SetProperty(ref _nameQuery, value)) ApplyFilters(); }
    }

    public string LocationQuery
    {
        get => _locationQuery;
        set { if (SetProperty(ref _locationQuery, value)) ApplyFilters(); }
    }

    public string MinimumPrice
    {
        get => _minimumPrice;
        set { if (SetProperty(ref _minimumPrice, value)) ApplyFilters(); }
    }

    public string MaximumPrice
    {
        get => _maximumPrice;
        set { if (SetProperty(ref _maximumPrice, value)) ApplyFilters(); }
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string FilterMessage
    {
        get => _filterMessage;
        private set => SetProperty(ref _filterMessage, value);
    }

    public string ImportMessage
    {
        get => _importMessage;
        private set
        {
            if (SetProperty(ref _importMessage, value)) OnPropertyChanged(nameof(HasImportMessage));
        }
    }

    public bool HasImportMessage => !string.IsNullOrEmpty(ImportMessage);

    public IReadOnlyList<ScienceParkCardViewModel> Results
    {
        get => _results;
        private set
        {
            if (SetProperty(ref _results, value))
            {
                OnPropertyChanged(nameof(ResultCountText));
                OnPropertyChanged(nameof(HasNoResults));
                OnPropertyChanged(nameof(MapPoints));
            }
        }
    }

    public string ResultCountText => $"{Results.Count} encontrados";
    public string SelectedCountText => $"{_selection.Count} para comparar";
    public bool HasNoResults => Results.Count == 0;
    public IReadOnlyList<ScienceParkMapPoint> MapPoints => Results
        .Select(result => (Result: result, Coordinates: result.Park.Coordinates))
        .Where(item => item.Coordinates?.IsValid == true)
        .Select(item => new ScienceParkMapPoint(
            item.Result.Name,
            item.Result.City,
            item.Coordinates!.Latitude,
            item.Coordinates.Longitude))
        .ToArray();
    public async Task LoadAsync()
    {
        StatusMessage = "A carregar parques...";
        try
        {
            var data = await _catalog.LoadAsync();
            _allParks = data.Parks;
            StatusMessage = data.IsDemonstration
                ? "Demonstração · dados fictícios"
                : "Dados do catálogo";
            ApplyFilters();
        }
        catch (Exception exception)
        {
            Trace.TraceError($"Failed to load science parks: {exception}");
            _allParks = [];
            Results = [];
            StatusMessage = "Falha ao carregar parques. Atualize para tentar de novo.";
        }
    }

    /// <summary>Importa parques de um XML validado pelo XSD; com erros nada é gravado (tudo ou nada).</summary>
    private async Task ImportXmlAsync()
    {
        if (_importer is null)
        {
            ImportMessage = "A importação precisa de uma base de dados SQL Server: defina PARKWISE_SQLSERVER_CONNECTION e reinicie a aplicação. Em modo de demonstração os parques são fictícios.";
            return;
        }

        var path = _pickXmlFile();
        if (string.IsNullOrWhiteSpace(path)) return; // o utilizador cancelou

        ImportMessage = "A importar parques...";
        ScienceParkImportResult result;
        await using (var stream = File.OpenRead(path))
            result = await _importer.ImportXmlAsync(stream);

        if (!result.Succeeded)
        {
            const int maxShown = 8;
            var lines = result.Errors.Take(maxShown).Select(error => $"• {error}").ToList();
            if (result.Errors.Count > maxShown) lines.Add($"• … e mais {result.Errors.Count - maxShown} erro(s).");
            ImportMessage = "Importação cancelada, nenhum parque foi gravado:" + Environment.NewLine + string.Join(Environment.NewLine, lines);
            return;
        }

        await LoadAsync();
        ImportMessage = $"Importação concluída: {result.Created} parque(s) criado(s) e {result.Updated} atualizado(s).";
    }

    public sealed record ScienceParkMapPoint(
        string Name,
        string City,
        double Latitude,
        double Longitude);

    private void ApplyFilters()
    {
        if (!TryReadPrice(MinimumPrice, out var minimum) || !TryReadPrice(MaximumPrice, out var maximum))
        {
            FilterMessage = "Introduza preços válidos, iguais ou superiores a zero.";
            Results = [];
            return;
        }

        if (minimum > maximum)
        {
            FilterMessage = "O preço mínimo não pode ser superior ao máximo.";
            Results = [];
            return;
        }

        FilterMessage = string.Empty;
        var required = ServiceFilters.Where(filter => filter.IsSelected).Select(filter => filter.Kind).ToArray();
        Results = ScienceParkSearch.Filter(_allParks, NameQuery, LocationQuery, required, minimum, maximum)
            .Select(park => new ScienceParkCardViewModel(park, _selection))
            .ToArray();
    }

    private static bool TryReadPrice(string text, out decimal? price)
    {
        price = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!decimal.TryParse(text, NumberStyles.Number, PortugueseCulture, out var value) || value < 0) return false;
        price = value;
        return true;
    }

    private void ClearFilters()
    {
        NameQuery = string.Empty;
        LocationQuery = string.Empty;
        MinimumPrice = string.Empty;
        MaximumPrice = string.Empty;
        foreach (var service in ServiceFilters) service.IsSelected = false;
        ApplyFilters();
    }

    private void ShowDetails(ScienceParkCardViewModel? park)
    {
        if (park is null) return;
        _pageState.DetailParkId = park.Id;
        _navigation.NavigateTo(PageKeys.ScienceParkDetails);
    }
}
