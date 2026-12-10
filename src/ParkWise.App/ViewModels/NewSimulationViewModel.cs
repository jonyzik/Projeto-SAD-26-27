using System.Collections.ObjectModel;
using System.Windows.Input;
using ParkWise.App.Navigation;
using ParkWise.Application.Simulations;
using ParkWise.Core;
using ParkWise.Core.Enums;
using System.IO;
using System.Text;
using Microsoft.Win32;
using ParkWise.Application.SimulationResults;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using System.Diagnostics;
using LiveChartsCore.Defaults;
using System.Globalization;
using System.Windows.Documents;
using System.Windows.Media;
using System.Text.RegularExpressions;
using System.Windows;


namespace ParkWise.App.ViewModels;

/// <summary>
/// Página «Nova simulação»: necessidades da empresa, parâmetros de custo, seleção de parques,
/// comparações AHP entre critérios, execução e apresentação dos resultados.
/// </summary>
public sealed class NewSimulationViewModel : ViewModelBase
{
    private readonly ISimulationService _service;
    private readonly SimulationSession _session;
    private readonly Action<string> _navigate;
    private bool _suspendRecalculation;

    private string _name = string.Empty;
    private string? _description;
    private string _areaText = string.Empty;
    private string _monthsText = string.Empty;
    private string _preferredCityText = string.Empty;
    private ISeries[] _costScoreSeries = [];
    private string _statusMessage = "A carregar parques...";
    private string _weightsSummary = string.Empty;
    private string _selectionSummary = string.Empty;
    private SimulationOutcome? _outcome;
    private ResultRowViewModel? _selectedResult;
    private string _resultsNotice = string.Empty;
    private bool _isDemonstration;
    private bool _isLoaded;

    public NewSimulationViewModel(ISimulationService service, SimulationSession session, Action<string> navigate)
    {
        _service = service;
        _session = session;
        _navigate = navigate;

        foreach (var (kind, name) in EvaluationCriteria.Required)
            Criteria.Add(new CriterionPreferenceViewModel(kind, name, RecalculateWeights));

        InitializeCommand = new AsyncRelayCommand(InitializeAsync, exception =>
        {
            System.Diagnostics.Trace.TraceError($"New simulation initialization failed: {exception}");
            StatusMessage = "Não foi possível carregar a página. Verifique a ligação.";
        });
        RunCommand = new AsyncParameterCommand(_ => RunAsync(), _ => _isLoaded);
        SaveCommand = new AsyncParameterCommand(_ => SaveAsync(), _ => CanSave);
        ExportCsvCommand = new RelayCommand(_ => ExportCsv());
        ExportPdfCommand = new RelayCommand(_ => ExportPdf());
        SelectAllParksCommand = new RelayCommand(_ => SetAllParks(true));
        ClearParksCommand = new RelayCommand(_ => SetAllParks(false));
        ResetImportanceCommand = new RelayCommand(_ => ResetImportance());
        BackToListCommand = new RelayCommand(_ => _navigate(PageKeys.Simulations));

        RecalculateWeights();
    }

    public ObservableCollection<SelectableParkViewModel> Parks { get; } = [];
    public ObservableCollection<CriterionPreferenceViewModel> Criteria { get; } = [];
    public ObservableCollection<ResultRowViewModel> Results { get; } = [];
    public ObservableCollection<string> Errors { get; } = [];

    public ICommand InitializeCommand { get; }
    public AsyncParameterCommand RunCommand { get; }
    public AsyncParameterCommand SaveCommand { get; }
    public ICommand ExportCsvCommand { get; }
    public ICommand ExportPdfCommand { get; }
    public ICommand SelectAllParksCommand { get; }
    public ICommand ClearParksCommand { get; }
    public ICommand ResetImportanceCommand { get; }
    public ICommand BackToListCommand { get; }

    #region Identificação, necessidades e parâmetros

    public string Name { get => _name; set => SetProperty(ref _name, value); }
    public string? Description { get => _description; set => SetProperty(ref _description, value); }
    public string AreaText { get => _areaText; set => SetInput(ref _areaText, value); }
    public string MonthsText { get => _monthsText; set => SetInput(ref _monthsText, value); }
    public string PreferredCityText { get => _preferredCityText; set => SetInput(ref _preferredCityText, value); }

    #endregion

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsDemonstration
    {
        get => _isDemonstration;
        private set => SetProperty(ref _isDemonstration, value);
    }

    public string WeightsSummary
    {
        get => _weightsSummary;
        private set => SetProperty(ref _weightsSummary, value);
    }

    public string SelectionSummary
    {
        get => _selectionSummary;
        private set => SetProperty(ref _selectionSummary, value);
    }

    public string ResultsNotice
    {
        get => _resultsNotice;
        private set => SetProperty(ref _resultsNotice, value);
    }

    public bool HasErrors => Errors.Count > 0;
    public bool HasResults => Results.Count > 0;
    public bool CanSave => _outcome is { Id: null } && Results.Count > 0;

    public string BestParkText => _outcome?.BestResult is { } best
        ? $"{best.ParkName} — {NumberInput.Percent(best.Score)} da prioridade global, {NumberInput.Money(best.Costs?.Monthly)} / mês"
        : "Nenhum parque cumpre as necessidades indicadas.";


    public string ResultsAnalysisText
    {
        get
        {
            if (_outcome is null)
                return string.Empty;

            var ranked = _outcome.RankedResults;
            var eligibleCount = ranked.Count;
            var excludedCount = _outcome.Results.Count - eligibleCount;
            var analysis = new StringBuilder();

            // 1. Panorama geral
            analysis.Append(
                $"Foram analisados {_outcome.Results.Count} parques, " +
                $"dos quais {eligibleCount} são elegíveis e {excludedCount} " +
                $"{(excludedCount == 1 ? "foi excluído" : "foram excluídos")} " +
                "por não cumprirem os requisitos definidos.");

            if (eligibleCount == 0)
            {
                analysis.AppendLine();
                analysis.Append(
                    "Não foi identificada nenhuma alternativa elegível. " +
                    "Recomenda-se rever os requisitos da empresa, os critérios " +
                    "obrigatórios e o conjunto de parques selecionados.");

                analysis.AppendLine();
                analysis.Append(
                    $"O rácio de consistência (CR) das comparações AHP é " +
                    $"{NumberInput.Percent(_outcome.Consistency.ConsistencyRatio)}. ");

                analysis.Append(
                    _outcome.Consistency.IsAcceptable
                        ? "O valor encontra-se dentro do limite aceitável de 10%."
                        : "O valor ultrapassa o limite recomendado de 10%, " +
                          "sendo aconselhável rever as comparações.");

                return analysis.ToString();
            }

            var best = ranked[0];

            // 2. Resultado global
            analysis.AppendLine();
            analysis.Append(
                $"A alternativa com melhor classificação é «{best.ParkName}», " +
                $"com uma prioridade global de {NumberInput.Percent(best.Score)}. " +
                "Esta é a alternativa que apresenta o melhor resultado " +
                "considerando o conjunto de critérios e as ponderações definidas.");

            // 3. Competitividade do ranking
            if (ranked.Count > 1)
            {
                var second = ranked[1];
                var difference = best.Score - second.Score;

                analysis.AppendLine();
                analysis.Append(
                    $"A diferença para o segundo classificado, «{second.ParkName}», " +
                    $"é de {NumberInput.Percent(difference)}.");

                if (difference <= 0.03m)
                {
                    analysis.Append(
                        " As duas alternativas apresentam pontuações muito próximas, " +
                        "pelo que a decisão é competitivamente equilibrada.");
                }
                else if (difference <= 0.07m)
                {
                    analysis.Append(
                        " Existe alguma diferenciação entre as duas alternativas, " +
                        "embora a segunda mantenha uma classificação competitiva.");
                }
                else
                {
                    analysis.Append(
                        " Verifica-se uma diferença considerável entre as duas " +
                        "alternativas mais bem classificadas.");
                }
            }
            else
            {
                analysis.AppendLine();
                analysis.Append(
                    "Existe apenas uma alternativa elegível, pelo que não é " +
                    "possível estabelecer uma comparação de ranking com " +
                    "outra alternativa que cumpra os requisitos.");
            }

            // 4. Perspetiva económica
            var parksWithCosts = ranked
                .Where(r => r.Costs?.Monthly is not null)
                .ToList();

            if (parksWithCosts.Count > 0 && best.Costs?.Monthly is not null)
            {
                var cheapest = parksWithCosts
                    .OrderBy(r => r.Costs!.Monthly)
                    .First();

                analysis.AppendLine();
                analysis.Append(
                    $"O custo mensal da alternativa recomendada é " +
                    $"{NumberInput.Money(best.Costs.Monthly)}.");

                if (cheapest.ParkId == best.ParkId)
                {
                    analysis.Append(
                        " Esta alternativa é também a que apresenta o menor " +
                        "custo mensal entre os parques elegíveis com custos conhecidos, " +
                        "reunindo a melhor classificação global e o menor custo.");
                }
                else
                {
                    var cheapestCost = cheapest.Costs!.Monthly;
                    var bestCost = best.Costs.Monthly;
                    var difference = bestCost - cheapestCost;

                    analysis.Append(
                        $" A alternativa mais económica é «{cheapest.ParkName}»" +
                        (cheapest.ParkId == best.ParkId
                            ? "."
                            : $" com um custo mensal de {NumberInput.Money(cheapestCost)}."));

                    if (difference > 0)
                    {
                        analysis.Append(
                            $" A alternativa recomendada representa um acréscimo " +
                            $"de {NumberInput.Money(difference)} por mês face " +
                            "à alternativa mais económica, sendo a recomendação " +
                            "determinada pela avaliação multicritério e não " +
                            "exclusivamente pelo custo.");
                    }
                }
            }
            else
            {
                analysis.AppendLine();
                analysis.Append(
                    "Não existem dados de custos suficientes para estabelecer " +
                    "uma comparação económica entre as alternativas elegíveis.");
            }

            // 5. Critérios com maior contribuição
            if (best.Contributions.Count > 0)
            {
                var topContributions = best.Contributions
                    .OrderByDescending(c => c.WeightedContribution)
                    .Take(3)
                    .ToList();

                analysis.AppendLine();
                analysis.Append(
                    "Na alternativa recomendada, os critérios com maior " +
                    "contribuição para a pontuação global são: ");

                analysis.Append(
                    string.Join(
                        ", ",
                        topContributions.Select(c =>
                            $"{c.Name} ({NumberInput.Percent(c.WeightedContribution)})")));

                analysis.Append(
                    ". Estes valores representam as contribuições ponderadas " +
                    "dos critérios para o resultado final.");
            }

            // 6. Consistência AHP
            analysis.AppendLine();
            analysis.Append(
                $"O rácio de consistência (CR) das comparações AHP é " +
                $"{NumberInput.Percent(_outcome.Consistency.ConsistencyRatio)}.");

            analysis.Append(
                _outcome.Consistency.IsAcceptable
                    ? " Este valor encontra-se dentro do limite aceitável de 10%, " +
                      "indicando consistência adequada nas comparações realizadas."
                    : " Este valor ultrapassa o limite recomendado de 10%, " +
                      "pelo que se aconselha a revisão das comparações " +
                      "par a par efetuadas.");

            // 7. Conclusão
            analysis.AppendLine();
            analysis.Append("Em síntese, ");

            if (ranked.Count > 1 && best.Score - ranked[1].Score <= 0.03m)
            {
                analysis.Append(
                    $"«{best.ParkName}» é a alternativa melhor classificada, " +
                    "mas a proximidade das pontuações recomenda que seja " +
                    "analisada também a segunda alternativa.");
            }
            else
            {
                analysis.Append(
                    $"«{best.ParkName}» constitui a alternativa melhor classificada " +
                    "segundo as necessidades, critérios e ponderações definidos. " +
                    "A decisão final deverá considerar também o contexto " +
                    "operacional da empresa.");
            }

            return analysis.ToString();
        }
    }
    
    public FlowDocument ResultsAnalysisDocument
{
    get
    {
        var document = new FlowDocument
        {
            PagePadding = new Thickness(0),
            LineHeight = 23,
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(28, 48, 39))
        };

        var text = ResultsAnalysisText;

        if (string.IsNullOrWhiteSpace(text))
            return document;

        // Identifica nomes entre aspas angulares,
        // percentagens e valores monetários.
        var pattern = @"«[^»]+»|\d+(?:[.,]\d+)?%|\d[\d\s.,]*\s?€";

        var paragraphs = text.Split(
            new[] { Environment.NewLine },
            StringSplitOptions.RemoveEmptyEntries);

        foreach (var paragraphText in paragraphs)
        {
            var paragraph = new Paragraph
            {
                Margin = new Thickness(0, 0, 0, 6)
            };

            var matches = Regex.Matches(paragraphText, pattern);
            var currentIndex = 0;

            foreach (Match match in matches)
            {
                // Texto normal antes do destaque
                if (match.Index > currentIndex)
                {
                    paragraph.Inlines.Add(new Run(
                        paragraphText.Substring(
                            currentIndex,
                            match.Index - currentIndex)));
                }

                // Texto destacado
                paragraph.Inlines.Add(new Run(match.Value)
                {
                    FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(
                        Color.FromRgb(46, 125, 79))
                });

                currentIndex = match.Index + match.Length;
            }

            // Texto restante
            if (currentIndex < paragraphText.Length)
            {
                paragraph.Inlines.Add(new Run(
                    paragraphText.Substring(currentIndex)));
            }

            document.Blocks.Add(paragraph);
        }

        return document;
    }
}

    public ISeries[] CostScoreSeries
    {
        get => _costScoreSeries;
        private set
        {
            _costScoreSeries = value;
            OnPropertyChanged(nameof(CostScoreSeries));
        }
    }

    public Axis[] CostScoreXAxes { get; private set; } =
    [
        new Axis
        {
            Name = "Pontuação AHP",
            MinLimit = 0,
            MaxLimit = 1
        }
    ];

    public Axis[] CostScoreYAxes { get; private set; } =
    [
        new Axis
        {
            Name = "Custo mensal (€)",
            MinLimit = 0,
            MaxLimit = 1
        }
    ];


    private void UpdateCostScoreChart()
    {
        var chartResults = Results
            .Where(r => r.IsEligible && r.Result.Costs is not null)
            .ToList();

        var points = chartResults
            .Select(r => new ObservablePoint(
                (double)r.Result.Score,
                (double)r.Result.Costs!.Monthly))
            .ToArray();

        if (points.Length > 0)
        {
            var minX = points.Min(p => p.X!.Value);
            var maxX = points.Max(p => p.X!.Value);

            var minY = points.Min(p => p.Y!.Value);
            var maxY = points.Max(p => p.Y!.Value);

            var xMargin = (maxX - minX) * 0.1;
            var yMargin = (maxY - minY) * 0.25;

            if (xMargin == 0) xMargin = 0.01;
            if (yMargin == 0) yMargin = 1;

            CostScoreXAxes =
            [
                new Axis
                {
                    Name = "Pontuação AHP",
                    MinLimit = Math.Max(0, minX - xMargin),
                    MaxLimit = maxX + xMargin
                }
            ];

            CostScoreYAxes =
            [
                new Axis
                {
                    Name = "Custo mensal (€)",
                    MinLimit = Math.Max(0, minY - yMargin),
                    MaxLimit = maxY + yMargin
                }
            ];

            OnPropertyChanged(nameof(CostScoreXAxes));
            OnPropertyChanged(nameof(CostScoreYAxes));
        }

        CostScoreSeries = chartResults
            .Select(r => new ScatterSeries<ObservablePoint>
            {
                Name = r.Result.ParkName,
                Values =
                [
                    new ObservablePoint(
                        (double)r.Result.Score,
                        (double)r.Result.Costs!.Monthly)
                ],
                GeometrySize = 12,
                XToolTipLabelFormatter = point =>
                    $"Pontuação AHP: {((double)point.Model!.X!).ToString("F3", CultureInfo.GetCultureInfo("pt-PT"))}",
                YToolTipLabelFormatter = point =>
                    $"Custo mensal: {((double)point.Model!.Y!).ToString("N2", CultureInfo.GetCultureInfo("pt-PT"))} €"
            })
            .ToArray();

        OnPropertyChanged(nameof(CostScoreSeries));
    }


    public ResultRowViewModel? SelectedResult
    {
        get => _selectedResult;
        set
        {
            if (!SetProperty(ref _selectedResult, value)) return;
            OnPropertyChanged(nameof(HasSelectedResult));
        }
    }

    public bool HasSelectedResult => SelectedResult is not null;

    public async Task InitializeAsync()
    {
        try
        {
            var catalog = await _service.GetCandidateParksAsync();
            IsDemonstration = catalog.IsDemonstration;
            Parks.Clear();
            foreach (var park in catalog.Parks) Parks.Add(new SelectableParkViewModel(park, OnParkSelectionChanged));

            var (simulationId, asCopy) = _session.Consume();
            SimulationOutcome? saved = simulationId is Guid id ? await _service.GetAsync(id) : null;
            if (saved is not null)
            {
                LoadFromOutcome(saved, asCopy);
            }
            else
            {
                ApplyNeeds(CompanyNeeds.Default);
                Name = $"Simulação de {DateTime.Now.ToString("dd/MM/yyyy HH:mm", NumberInput.Portuguese)}";
                StatusMessage = simulationId is null
                    ? DefaultStatus()
                    : "A simulação pedida já não existe. Foi aberta uma nova simulação.";
            }
        }
        catch (Exception)
        {
            StatusMessage = "Não foi possível carregar os parques. Verifique a ligação à base de dados.";
        }
        finally
        {
            _isLoaded = true;
            RunCommand.RaiseCanExecuteChanged();
            OnParkSelectionChanged();
        }
    }

    private string DefaultStatus() => IsDemonstration
        ? "Demonstração: os parques apresentados são fictícios."
        : "Defina as necessidades da empresa, selecione os parques e indique a importância de cada critério.";

    private void LoadFromOutcome(SimulationOutcome saved, bool asCopy)
    {
        _suspendRecalculation = true;
        try
        {
            ApplyNeeds(saved.Needs);
            Name = asCopy ? $"Cópia de {saved.Name}" : saved.Name;
            Description = saved.Description;

            var selected = saved.CandidateParkIds.ToHashSet();
            foreach (var park in Parks) park.IsSelected = selected.Contains(park.Id);

            var mandatory = saved.MandatoryCriteria.ToHashSet();
            foreach (var criterion in Criteria) criterion.IsMandatory = mandatory.Contains(criterion.Kind);

            var importance = saved.CriterionImportance;
            foreach (var criterion in Criteria)
                criterion.Importance = importance.TryGetValue(criterion.Kind, out var value)
                    ? value
                    : ImportanceScale.Default;
        }
        finally
        {
            _suspendRecalculation = false;
        }

        RecalculateWeights();

        var missing = saved.CandidateParkIds.Count(id => Parks.All(p => p.Id != id));
        if (asCopy)
        {
            ClearResults();
            StatusMessage = "Cópia criada a partir de uma simulação guardada. Ajuste os parâmetros e execute.";
        }
        else
        {
            ShowOutcome(saved);
            var hasDetail = saved.Results.Where(r => r.IsEligible).All(r => r.Contributions.Count > 0);
            ResultsNotice = $"Resultados guardados em {NumberInput.LocalDate(saved.ExecutedAtUtc)}." + (hasDetail
                ? " Se executar novamente, será criada uma nova simulação."
                : " Execute novamente para ver a contribuição de cada critério (será criada uma nova simulação).");
            StatusMessage = $"Simulação «{saved.Name}» aberta.";
        }

        if (missing > 0)
            StatusMessage += $" {missing} parque(s) desta simulação já não existe(m) no catálogo.";
    }

    private void ApplyNeeds(CompanyNeeds needs)
    {
        _suspendRecalculation = true;
        try
        {
            AreaText = NumberInput.Format(needs.RequiredAreaSquareMetres);
            MonthsText = needs.ContractDurationMonths.ToString(NumberInput.Portuguese);
            PreferredCityText = needs.PreferredCity;
        }
        finally
        {
            _suspendRecalculation = false;
        }

        UpdateCostEstimates();
    }

    /// <summary>Converte a área e a duração do contrato do formulário; devolve os erros de formato encontrados.</summary>
    private CompanyNeeds? TryReadNeeds(List<string> errors)
    {
        var initialErrors = errors.Count;
        if (!NumberInput.TryParseDecimal(AreaText, out var area))
            errors.Add("«Área necessária» tem de ser um número.");
        if (!NumberInput.TryParseInt(MonthsText, out var months))
            errors.Add("«Duração do contrato» tem de ser um número inteiro.");
        return errors.Count > initialErrors ? null : new CompanyNeeds(area, months, PreferredCityText);
    }

    private SimulationRequest? TryBuildRequest(List<string> errors)
    {
        var needs = TryReadNeeds(errors);
        if (needs is null) return null;
        return new SimulationRequest(
            Name, Description, needs,
            Parks.Where(p => p.IsSelected).Select(p => p.Id).ToArray(),
            CurrentImportance(),
            Criteria.Where(c => c.IsMandatory).Select(c => c.Kind).ToArray());
    }

    private async Task RunAsync()
    {
        var errors = new List<string>();
        var request = TryBuildRequest(errors);
        if (request is not null) errors.AddRange(SimulationRequestValidator.Validate(request));
        SetErrors(errors);
        if (errors.Count > 0 || request is null)
        {
            StatusMessage = "Corrija os dados assinalados antes de executar a simulação.";
            return;
        }

        StatusMessage = "A executar a simulação...";
        try
        {
            var outcome = await _service.RunAsync(request);
            ShowOutcome(outcome);
            ResultsNotice = outcome.IsDemonstration
                ? "Resultados calculados com parques fictícios."
                : string.Empty;
            StatusMessage = outcome.RankedResults.Count > 0
                ? "Simulação executada. Reveja os resultados e guarde-a, se pretender."
                : "Simulação executada, mas nenhum parque cumpre as necessidades indicadas.";
        }
        catch (SimulationValidationException exception)
        {
            SetErrors(exception.Errors);
            StatusMessage = "Corrija os dados assinalados antes de executar a simulação.";
        }
        catch (Exception)
        {
            StatusMessage = "Não foi possível executar a simulação. Verifique a ligação à base de dados.";
        }
    }

    private async Task SaveAsync()
    {
        if (_outcome is null || _outcome.Id is not null) return;
        try
        {
            var id = await _service.SaveAsync(_outcome);
            _outcome = _outcome with { Id = id };
            StatusMessage = $"Simulação «{_outcome.Name}» guardada.";
        }
        catch (Exception)
        {
            StatusMessage = "Não foi possível guardar a simulação. Verifique a ligação à base de dados.";
        }

        RaiseOutcomeChanged();
    }

    private void ShowOutcome(SimulationOutcome outcome)
    {
        _outcome = outcome;
        Results.Clear();
        var maxScore = outcome.RankedResults.Count > 0 ? outcome.RankedResults.Max(r => r.Score) : 0;
        foreach (var result in outcome.Results) Results.Add(new ResultRowViewModel(result, maxScore));
        SelectedResult = Results.FirstOrDefault();
        RaiseOutcomeChanged();
        UpdateCostScoreChart();
    }

    private void ClearResults()
    {
        _outcome = null;
        Results.Clear();
        SelectedResult = null;
        ResultsNotice = string.Empty;
        RaiseOutcomeChanged();
    }

    private void RaiseOutcomeChanged()
    {
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(BestParkText));
        OnPropertyChanged(nameof(ResultsAnalysisText));
        OnPropertyChanged(nameof(ResultsAnalysisDocument));

        SaveCommand.RaiseCanExecuteChanged();
    }

    private void SetErrors(IEnumerable<string> errors)
    {
        Errors.Clear();
        foreach (var error in errors.Distinct()) Errors.Add(error);
        OnPropertyChanged(nameof(HasErrors));
    }

    private void SetInput(ref string field, string value,
        [System.Runtime.CompilerServices.CallerMemberName]
        string? name = null)
    {
        if (!SetProperty(ref field, value, name)) return;
        if (!_suspendRecalculation) UpdateCostEstimates();
    }

    private void UpdateCostEstimates()
    {
        var needs = TryReadNeeds([]);
        var valid = needs is not null && SimulationRequestValidator.ValidateNeeds(needs).Count == 0;
        foreach (var park in Parks)
        {
            park.EstimatedMonthlyCost = valid && park.Rent is > 0
                ? $"{NumberInput.Money(_service.EstimateCosts(park.Rent.Value, needs!).Monthly)} / mês"
                : "—";
        }
    }

    private void OnParkSelectionChanged()
    {
        var selected = Parks.Count(p => p.IsSelected);
        SelectionSummary = Parks.Count == 0
            ? "Não existem parques registados."
            : $"{selected} de {Parks.Count} parques selecionados (mínimo {SimulationRequestValidator.MinimumCandidateParks}).";
    }

    private void SetAllParks(bool selected)
    {
        foreach (var park in Parks) park.IsSelected = selected;
    }

    private IReadOnlyDictionary<CriterionKind, int> CurrentImportance() =>
        Criteria.ToDictionary(c => c.Kind, c => c.ImportanceValue);

    private void ResetImportance()
    {
        _suspendRecalculation = true;
        try
        {
            foreach (var criterion in Criteria) criterion.Importance = ImportanceScale.Default;
        }
        finally
        {
            _suspendRecalculation = false;
        }

        RecalculateWeights();
    }

    private void RecalculateWeights()
    {
        if (_suspendRecalculation) return;
        var preview = _service.PreviewWeights(
            CurrentImportance(),
            Criteria.Where(c => c.IsMandatory).Select(c => c.Kind).ToArray());

        var max = preview.Weights.Max(w => w.Weight);
        foreach (var criterion in Criteria)
        {
            var weight = preview.Weights.Single(w => w.Kind == criterion.Kind).Weight;
            criterion.Weight = weight;
            criterion.BarValue = max > 0 ? (double)(weight / max) : 0;
        }

        var top = Criteria.Where(c => c.ImportanceValue == Criteria.Max(x => x.ImportanceValue)).Select(c => c.Name)
            .ToArray();
        WeightsSummary = Criteria.All(c => c.ImportanceValue == Criteria[0].ImportanceValue)
            ? "Todos os critérios têm a mesma importância: cada um pesa 1/10 na decisão."
            : $"Critério{(top.Length > 1 ? "s" : "")} com mais peso: {string.Join(", ", top)}.";
    }


    private void ExportCsv()
    {
        if (_outcome is null || Results.Count == 0)
        {
            StatusMessage = "Não existem resultados para exportar.";
            return;
        }

        var invalidCharacters = Path.GetInvalidFileNameChars();

        var fileName = new string(
            _outcome.Name
                .Select(character =>
                    invalidCharacters.Contains(character) ? '_' : character)
                .ToArray());

        if (string.IsNullOrWhiteSpace(fileName))
            fileName = "simulacao";

        var dialog = new SaveFileDialog
        {
            Title = "Exportar resultados da simulação",
            FileName = fileName + ".csv",
            DefaultExt = ".csv",
            AddExtension = true,
            Filter = "Ficheiros CSV (*.csv)|*.csv",
            OverwritePrompt = true
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            var csv = SimulationCsvExporter.ToCsv(_outcome);

            File.WriteAllText(
                dialog.FileName,
                csv,
                new UTF8Encoding(true));

            StatusMessage = "Resultados exportados com sucesso.";
        }
        catch (Exception)
        {
            StatusMessage = "Não foi possível exportar os resultados CSV.";
        }
    }

    private void ExportPdf()
    {
        if (_outcome is null || Results.Count == 0)
        {
            StatusMessage = "Não existem resultados para exportar.";
            return;
        }

        var invalidCharacters = Path.GetInvalidFileNameChars();

        var fileName = new string(
            _outcome.Name
                .Select(character =>
                    invalidCharacters.Contains(character) ? '_' : character)
                .ToArray());

        if (string.IsNullOrWhiteSpace(fileName))
            fileName = "simulacao";

        var dialog = new SaveFileDialog
        {
            Title = "Exportar relatório PDF",
            FileName = fileName + ".pdf",
            DefaultExt = ".pdf",
            AddExtension = true,
            Filter = "Documentos PDF (*.pdf)|*.pdf",
            OverwritePrompt = true
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            SimulationPdfExporter.Export(_outcome, dialog.FileName);

            StatusMessage = "Relatório PDF exportado com sucesso.";
        }
        catch (Exception)
        {
            StatusMessage = "Não foi possível exportar o relatório PDF.";
        }
    }
}