using System.Diagnostics;
using System.Windows.Input;
using ParkWise.App.Navigation;
using ParkWise.Application.ScienceParks;
using ParkWise.Core;
using ParkWise.Core.Enums;

namespace ParkWise.App.ViewModels;

/// <summary>Pontuação (0 a 10) de um serviço no formulário de parque.</summary>
public sealed class ScienceParkScoreFieldViewModel(CriterionKind kind, string name) : ViewModelBase
{
    private string _text = string.Empty;

    public CriterionKind Kind { get; } = kind;
    public string Name { get; } = name;

    public string Text
    {
        get => _text;
        set => SetProperty(ref _text, value);
    }
}

/// <summary>Formulário para registar um parque novo ou editar um existente (RF3).</summary>
public sealed class ScienceParkFormViewModel : ViewModelBase
{
    public const string DemonstrationMessage =
        "O registo e a edição de parques precisam de uma base de dados SQL Server: defina PARKWISE_SQLSERVER_CONNECTION e reinicie a aplicação. Em modo de demonstração os parques são fictícios.";

    private readonly ScienceParkPageState _pageState;
    private readonly IPageNavigation _navigation;
    private readonly IScienceParkService? _service;
    private Guid? _editingId;
    private string _name = string.Empty;
    private string? _district;
    private string _city = string.Empty;
    private string _address = string.Empty;
    private string _description = string.Empty;
    private string _priceText = string.Empty;
    private string _statusMessage = string.Empty;
    private string _validationMessage = string.Empty;

    // O serviço só existe com SQL Server configurado; em modo de demonstração fica null.
    public ScienceParkFormViewModel(
        ScienceParkPageState pageState,
        IPageNavigation navigation,
        IScienceParkService? service = null)
    {
        _pageState = pageState;
        _navigation = navigation;
        _service = service;
        Scores = ScienceParkInputValidator.ScoredCriteria
            .Select(kind => new ScienceParkScoreFieldViewModel(
                kind, EvaluationCriteria.Required.First(criterion => criterion.Kind == kind).Name))
            .ToArray();
        SaveCommand = new AsyncRelayCommand(SaveAsync, exception =>
        {
            Trace.TraceError($"Science park save failed: {exception}");
            ValidationMessage = exception is InvalidOperationException
                ? exception.Message
                : "Falha ao guardar o parque. Confirme a ligação à base de dados e tente de novo.";
        });
        CancelCommand = new RelayCommand(_ => Cancel());
    }

    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }
    public IReadOnlyList<string> Districts => PortugueseDistricts.All;
    public IReadOnlyList<ScienceParkScoreFieldViewModel> Scores { get; }

    public bool IsEditing => _editingId.HasValue;
    public string Heading => IsEditing ? "Editar parque" : "Novo parque";

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    public string? District
    {
        get => _district;
        set => SetProperty(ref _district, value);
    }

    public string City
    {
        get => _city;
        set => SetProperty(ref _city, value);
    }

    public string Address
    {
        get => _address;
        set => SetProperty(ref _address, value);
    }

    public string Description
    {
        get => _description;
        set => SetProperty(ref _description, value);
    }

    public string PriceText
    {
        get => _priceText;
        set => SetProperty(ref _priceText, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string ValidationMessage
    {
        get => _validationMessage;
        private set
        {
            if (SetProperty(ref _validationMessage, value)) OnPropertyChanged(nameof(HasValidationMessage));
        }
    }

    public bool HasValidationMessage => !string.IsNullOrEmpty(ValidationMessage);

    /// <summary>Prepara o formulário: vazio para um parque novo ou preenchido com os dados do parque a editar.</summary>
    public async Task LoadAsync()
    {
        ValidationMessage = string.Empty;
        _editingId = _pageState.EditParkId;
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(Heading));

        if (_service is null)
        {
            Reset();
            StatusMessage = DemonstrationMessage;
            return;
        }

        if (_editingId is not Guid id)
        {
            Reset();
            StatusMessage = "Preencha os dados do novo parque. As pontuações vão de 0 a 10 (0 = o serviço não existe).";
            return;
        }

        try
        {
            var park = await _service.GetAsync(id);
            if (park is null)
            {
                Reset();
                StatusMessage = "Parque não encontrado.";
                return;
            }

            Fill(park);
            StatusMessage = "Altere os dados e guarde.";
        }
        catch (Exception exception)
        {
            Trace.TraceError($"Failed to load science park for editing: {exception}");
            Reset();
            StatusMessage = "Falha ao carregar o parque. Volte atrás e tente de novo.";
        }
    }

    private async Task SaveAsync()
    {
        ValidationMessage = string.Empty;
        if (_service is null)
        {
            ValidationMessage = DemonstrationMessage;
            return;
        }

        var errors = new List<string>();
        if (District is null) errors.Add("Escolha o distrito.");
        if (!NumberInput.TryParseDecimal(PriceText, out var price))
            errors.Add("Indique o preço mensal por m² (um número, por exemplo 12,50).");

        var scores = new Dictionary<CriterionKind, decimal>();
        foreach (var field in Scores)
        {
            if (NumberInput.TryParseDecimal(field.Text, out var score)) scores[field.Kind] = score;
            else errors.Add($"Indique a pontuação de «{field.Name}» (um número de 0 a 10).");
        }

        if (errors.Count > 0)
        {
            ValidationMessage = FormatErrors(errors);
            return;
        }

        var input = new ScienceParkInput(
            Name, District!, City, Clean(Address), Clean(Description), price, scores);
        var result = _editingId is Guid id
            ? await _service.UpdateAsync(id, input)
            : await _service.CreateAsync(input);

        if (!result.Succeeded)
        {
            ValidationMessage = FormatErrors(result.Errors);
            return;
        }

        _pageState.EditParkId = null;
        _pageState.DetailParkId = result.Id;
        _navigation.NavigateTo(PageKeys.ScienceParkDetails);
    }

    private void Cancel()
    {
        if (_editingId is Guid id)
        {
            _pageState.DetailParkId = id;
            _pageState.EditParkId = null;
            _navigation.NavigateTo(PageKeys.ScienceParkDetails);
            return;
        }

        _pageState.EditParkId = null;
        _navigation.NavigateTo(PageKeys.ScienceParks);
    }

    private void Reset()
    {
        Name = string.Empty;
        District = null;
        City = string.Empty;
        Address = string.Empty;
        Description = string.Empty;
        PriceText = string.Empty;
        foreach (var field in Scores) field.Text = string.Empty;
    }

    private void Fill(ScienceParkDetails park)
    {
        Name = park.Name;
        District = park.District;
        City = park.City;
        Address = park.Address ?? string.Empty;
        Description = park.Description ?? string.Empty;
        PriceText = park.MonthlyRentPerSquareMetre is decimal rent ? NumberInput.Format(rent) : string.Empty;
        foreach (var field in Scores)
            field.Text = park.Scores.TryGetValue(field.Kind, out var score) ? NumberInput.Format(score) : string.Empty;
    }

    private static string? Clean(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string FormatErrors(IEnumerable<string> errors) =>
        string.Join(Environment.NewLine, errors.Select(error => $"• {error}"));
}
