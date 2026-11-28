using System.Globalization;
using System.Text;
using ParkWise.Application.Simulations;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ParkWise.Application.SimulationResults;

public static class SimulationPdfExporter
{
    private static readonly CultureInfo PtCulture =
        CultureInfo.GetCultureInfo("pt-PT");

    private static readonly string[] ChartColors =
    [
        "#2878C7", "#27977D", "#D99035", "#8B63C7",
        "#D65B72", "#52A5B5", "#A1A83A", "#64748B", "#C16B3B"
    ];

    /// <summary>
    /// Acima deste número de linhas, um bloco deixa de ser "mantido inteiro"
    /// numa página (ShowEntire) e passa a poder dividir-se. Isto evita
    /// DocumentLayoutException quando um bloco é maior do que uma página.
    /// </summary>
    private const int MaxKeepTogetherRows = 12;

    public static void Export(SimulationOutcome outcome, string filePath)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        if (string.IsNullOrWhiteSpace(filePath))
            throw new ArgumentException("O caminho do ficheiro é inválido.", nameof(filePath));

        QuestPDF.Settings.License = LicenseType.Community;

        var eligibleResults = outcome.Results
            .Where(r => r.IsEligible)
            .OrderBy(r => r.Ranking ?? int.MaxValue)
            .ToList();

        var ineligibleResults = outcome.Results
            .Where(r => !r.IsEligible)
            .OrderBy(r => r.ParkName)
            .ToList();

        Document.Create(document =>
            {
                document.Page(page =>
                {
                    page.Size(PageSizes.A4.Landscape());
                    page.Margin(30);
                    page.DefaultTextStyle(style => style.FontSize(9));

                    page.Header().Element(container => ComposeHeader(container, outcome));

                    page.Content().Column(column =>
                    {
                        column.Spacing(12);

                        ComposeSimulationInfo(column, outcome);
                        ComposeRanking(column, eligibleResults);
                        ComposeCosts(column, eligibleResults);
                        ComposeCostScoreScatter(column, eligibleResults);
                        ComposeParkAnalysis(column, eligibleResults);
                        ComposeIneligibleParks(column, ineligibleResults);
                        ComposeAHP(column, outcome);
                    });

                    page.Footer().AlignCenter().Text(text =>
                    {
                        text.Span("ParkWise | Relatório de simulação     ");
                        text.Span("Página ");
                        text.CurrentPageNumber();
                        text.Span(" / ");
                        text.TotalPages();
                    });
                });
            })
            .GeneratePdf(filePath);
    }

    // =========================================================
    // CABEÇALHO
    // =========================================================

    private static void ComposeHeader(
        IContainer container,
        SimulationOutcome outcome)
    {
        container.Column(column =>
        {
            column.Item()
                .Text("ParkWise")
                .FontSize(22)
                .Bold();

            column.Item()
                .Text("Relatório de resultados da simulação")
                .FontSize(14);

            column.Item()
                .Text(outcome.Name)
                .FontSize(11)
                .SemiBold();

            column.Item()
                .PaddingTop(5)
                .LineHorizontal(1)
                .LineColor(Colors.Grey.Lighten2);
        });
    }

    // =========================================================
    // HELPERS DE PAGINAÇÃO
    // =========================================================

    /// <summary>
    /// Cria um bloco (título + conteúdo) que não se parte entre páginas.
    ///  - keepEntire = true  → ShowEntire: o bloco inteiro cabe na página atual
    ///    ou passa todo para a seguinte.
    ///  - keepEntire = false → EnsureSpace: o bloco pode dividir-se, mas só
    ///    começa se houver pelo menos minSpace disponível (evita títulos
    ///    isolados no fim da página).
    /// </summary>
    private static void KeepTogether(
        ColumnDescriptor column,
        bool keepEntire,
        float minSpace,
        Action<ColumnDescriptor> content)
    {
        var container = column.Item();

        var guarded = keepEntire
            ? container.ShowEntire()
            : container.EnsureSpace(minSpace);

        guarded.Column(group =>
        {
            group.Spacing(6);
            content(group);
        });
    }

    /// <summary>
    /// Cada ponto do relatório começa obrigatoriamente numa página nova.
    /// </summary>
    private static void StartNewPage(ColumnDescriptor column)
    {
        column.Item().PageBreak();
    }

    private static void SectionTitle(ColumnDescriptor group, string title)
    {
        group.Item()
            .Text(title)
            .FontSize(14)
            .Bold();
    }

    // =========================================================
    // 1. INFORMAÇÃO DA SIMULAÇÃO
    // =========================================================

    private static void ComposeSimulationInfo(
        ColumnDescriptor column,
        SimulationOutcome outcome)
    {
        KeepTogether(column, keepEntire: true, minSpace: 0, group =>
        {
            SectionTitle(group, "1. Informação da simulação");

            group.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(1);
                    columns.RelativeColumn(2);
                    columns.RelativeColumn(1);
                    columns.RelativeColumn(2);
                });

                InfoCell(table, "Data de execução",
                    outcome.ExecutedAtUtc.ToLocalTime()
                        .ToString("dd/MM/yyyy HH:mm", PtCulture));

                InfoCell(table, "ID",
                    outcome.Id?.ToString() ?? "Não disponível");

                InfoCell(table, "Área necessária",
                    $"{outcome.Needs.RequiredAreaSquareMetres:N2} m²");

                InfoCell(table, "Duração do contrato",
                    $"{outcome.Needs.ContractDurationMonths} meses");

                InfoCell(table, "Descrição",
                    string.IsNullOrWhiteSpace(outcome.Description)
                        ? "Sem descrição"
                        : outcome.Description);

                InfoCell(table, "Dados de demonstração",
                    outcome.IsDemonstration ? "Sim" : "Não");
            });
        });
    }

    // =========================================================
    // 2. RANKING + GRÁFICO DE BARRAS
    // =========================================================

    private static void ComposeRanking(
        ColumnDescriptor column,
        List<ParkSimulationResult> results)
    {
        StartNewPage(column);

        if (results.Count == 0)
        {
            KeepTogether(column, keepEntire: true, minSpace: 0, group =>
            {
                SectionTitle(group, "2. Ranking dos parques elegíveis");
                group.Item().Text("Não existem parques elegíveis.");
            });
            return;
        }

        // Título + gráfico ficam sempre juntos
        KeepTogether(
            column,
            keepEntire: results.Count <= MaxKeepTogetherRows,
            minSpace: 160,
            group =>
            {
                SectionTitle(group, "2. Ranking dos parques elegíveis");

                ComposeBarChart(
                    group,
                    "Pontuação AHP por parque",
                    results.Select(r => (r.ParkName, r.Score)),
                    ChartColors[0],
                    FormatNumber);
            });

        // Tabela com cabeçalho repetido em cada página
        column.Item().EnsureSpace(90).Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.ConstantColumn(35);
                columns.RelativeColumn(3);
                columns.RelativeColumn(2);
                columns.RelativeColumn(1);
                columns.RelativeColumn(1);
            });

            TableHeader(table, "Pos.", "Parque", "Cidade", "Pontuação", "Elegível");

            foreach (var result in results)
            {
                BodyCell(table, result.Ranking?.ToString() ?? "-");
                BodyCell(table, result.ParkName);
                BodyCell(table, result.City);
                BodyCell(table, FormatNumber(result.Score));
                BodyCell(table, "Sim");
            }
        });
    }

    // =========================================================
    // 3. CUSTOS + GRÁFICO DE BARRAS
    // =========================================================

    private static void ComposeCosts(
        ColumnDescriptor column,
        List<ParkSimulationResult> results)
    {
        StartNewPage(column);

        var parksWithCosts = results
            .Where(r => r.Costs is not null)
            .ToList();

        void CostsTable(ColumnDescriptor target)
        {
            target.Item().EnsureSpace(90).Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(3);
                    columns.RelativeColumn(1);
                    columns.RelativeColumn(1);
                    columns.RelativeColumn(1);
                });

                TableHeader(table, "Parque", "Mensal", "Anual", "Contrato");

                foreach (var result in results)
                {
                    BodyCell(table, result.ParkName);
                    BodyCell(table, FormatCurrency(result.Costs?.Monthly));
                    BodyCell(table, FormatCurrency(result.Costs?.Annual));
                    BodyCell(table, FormatCurrency(result.Costs?.ContractTotal));
                }
            });
        }

        if (parksWithCosts.Count > 0)
        {
            // Título + gráfico juntos
            KeepTogether(
                column,
                keepEntire: parksWithCosts.Count <= MaxKeepTogetherRows,
                minSpace: 160,
                group =>
                {
                    SectionTitle(group, "3. Custos operacionais");

                    ComposeBarChart(
                        group,
                        "Custo mensal por parque",
                        parksWithCosts.Select(r => (
                            r.ParkName,
                            r.Costs!.Monthly
                        )),
                        ChartColors[1],
                        FormatCurrencyValue);
                });

            CostsTable(column);
        }
        else
        {
            // Sem gráfico: título + tabela no mesmo bloco
            KeepTogether(column, keepEntire: false, minSpace: 120, group =>
            {
                SectionTitle(group, "3. Custos operacionais");
                CostsTable(group);
            });
        }
    }

    // =========================================================
    // 4. GRÁFICO DE DISPERSÃO - CUSTO VS PONTUAÇÃO
    // =========================================================

    private static void ComposeCostScoreScatter(
        ColumnDescriptor column,
        List<ParkSimulationResult> results)
    {
        var items = results
            .Where(r => r.Costs is not null)
            .ToList();

        if (items.Count < 2)
            return;

        StartNewPage(column);

        var svg = CreateScatterSvg(items);

        // Título + descrição + gráfico: tudo na mesma página
        KeepTogether(column, keepEntire: true, minSpace: 0, group =>
        {
            SectionTitle(group, "4. Relação entre custo e pontuação");

            group.Item().Text(
                    "Cada ponto representa um parque elegível. " +
                    "Uma pontuação mais elevada e um custo mais baixo " +
                    "podem indicar uma alternativa interessante.")
                .FontSize(9);

            group.Item()
                .Height(270)
                .Svg(svg)
                .FitArea();
        });
    }

    private static string CreateScatterSvg(
        List<ParkSimulationResult> results)
    {
        const double width = 760;
        const double height = 340;
        const double left = 80;
        const double right = 710;
        const double top = 30;
        const double bottom = 275;

        var minScore = (double)results.Min(r => r.Score);
        var maxScore = (double)results.Max(r => r.Score);

        var costs = results.Select(r => (double)r.Costs!.Monthly).ToList();
        var minCost = costs.Min();
        var maxCost = costs.Max();

        if (Math.Abs(maxScore - minScore) < 0.000001)
        {
            minScore -= 0.1;
            maxScore += 0.1;
        }

        if (Math.Abs(maxCost - minCost) < 0.000001)
        {
            minCost = Math.Max(0, minCost - 1);
            maxCost += 1;
        }

        var builder = new StringBuilder();

        builder.Append($"""
                        <svg xmlns="http://www.w3.org/2000/svg"
                             width="{width}" height="{height}"
                             viewBox="0 0 {width} {height}">
                        """);

        // Fundo
        builder.Append("""
                       <rect width="760" height="340" fill="#FFFFFF"/>
                       """);

        // Grelha horizontal
        for (var i = 0; i <= 4; i++)
        {
            var y = top + (bottom - top) * i / 4;

            builder.Append($"""
                            <line x1="{left}" y1="{y}" x2="{right}" y2="{y}"
                                  stroke="#E5E7EB" stroke-width="1"/>
                            """);
        }

        // Eixos
        builder.Append($"""
                        <line x1="{left}" y1="{top}" x2="{left}" y2="{bottom}"
                              stroke="#64748B" stroke-width="1.5"/>
                        <line x1="{left}" y1="{bottom}" x2="{right}" y2="{bottom}"
                              stroke="#64748B" stroke-width="1.5"/>
                        """);

        // Título dos eixos
        builder.Append($"""
                        <text x="{(left + right) / 2}" y="325"
                              font-family="Lato" font-size="13"
                              text-anchor="middle" fill="#374151">
                            Pontuação AHP (mais elevada = melhor)
                        </text>
                        <text x="20" y="{(top + bottom) / 2}"
                              transform="rotate(-90 20 {(top + bottom) / 2})"
                              font-family="Lato" font-size="13"
                              text-anchor="middle" fill="#374151">
                            Custo mensal (€)
                        </text>
                        """);

        // Pontos e etiquetas
        for (var i = 0; i < results.Count; i++)
        {
            var result = results[i];
            var score = (double)result.Score;
            var cost = (double)result.Costs!.Monthly;

            var x = left + (score - minScore) / (maxScore - minScore)
                * (right - left);

            // Custo baixo no topo, custo alto em baixo
            var y = bottom - (cost - minCost) / (maxCost - minCost)
                * (bottom - top);

            var color = ChartColors[i % ChartColors.Length];
            var label = EscapeXml(Shorten(result.ParkName, 18));

            builder.Append($"""
                            <circle cx="{x.ToString("0.##", CultureInfo.InvariantCulture)}"
                                    cy="{y.ToString("0.##", CultureInfo.InvariantCulture)}"
                                    r="6" fill="{color}" stroke="#FFFFFF" stroke-width="1.5"/>
                            <text x="{(x + 9).ToString("0.##", CultureInfo.InvariantCulture)}"
                                  y="{(y - 8).ToString("0.##", CultureInfo.InvariantCulture)}"
                                  font-family="Lato" font-size="10" fill="#374151">
                                {label}
                            </text>
                            """);
        }

        builder.Append("</svg>");
        return builder.ToString();
    }

    // =========================================================
    // 5. ANÁLISE DOS PARQUES
    // O título fica no mesmo bloco do 1.º parque; cada parque é
    // um bloco que não se parte entre páginas.
    // =========================================================

    private static void ComposeParkAnalysis(
        ColumnDescriptor column,
        List<ParkSimulationResult> results)
    {
        const string title = "5. Análise dos parques elegíveis";

        StartNewPage(column);

        if (results.Count == 0)
        {
            KeepTogether(column, keepEntire: true, minSpace: 0, group =>
            {
                SectionTitle(group, title);
                group.Item().Text("Não existem parques elegíveis.");
            });
            return;
        }

        for (var i = 0; i < results.Count; i++)
        {
            var result = results[i];
            var isFirst = i == 0;

            KeepTogether(column, keepEntire: true, minSpace: 0, group =>
            {
                if (isFirst)
                    SectionTitle(group, title);

                ComposeParkCard(group, result);
            });
        }
    }

    private static void ComposeParkCard(
        ColumnDescriptor group,
        ParkSimulationResult result)
    {
        group.Item()
            .BorderBottom(1)
            .BorderColor(Colors.Grey.Lighten2)
            .PaddingBottom(6)
            .Column(details =>
            {
                details.Spacing(3);

                details.Item().Text(
                        $"{result.Ranking}. {result.ParkName} — {result.City}")
                    .Bold();

                details.Item().Text(
                    $"Pontuação AHP: {FormatNumber(result.Score)}");

                details.Item().Text("Pontos fortes").SemiBold();

                details.Item().Text(
                    result.Strengths.Count == 0
                        ? "Não identificados."
                        : string.Join(" • ", result.Strengths));

                details.Item().Text("Pontos fracos").SemiBold();

                details.Item().Text(
                    result.Weaknesses.Count == 0
                        ? "Não identificados."
                        : string.Join(" • ", result.Weaknesses));
            });
    }

    // =========================================================
    // 6. PARQUES NÃO ELEGÍVEIS
    // =========================================================

    private static void ComposeIneligibleParks(
        ColumnDescriptor column,
        List<ParkSimulationResult> results)
    {
        StartNewPage(column);

        KeepTogether(column, keepEntire: false, minSpace: 120, group =>
        {
            SectionTitle(group, "6. Parques não elegíveis");

            if (results.Count == 0)
            {
                group.Item().Text("Não existem parques não elegíveis.");
                return;
            }

            group.Item().Table(table =>
            {
                table.ColumnsDefinition(columns =>
                {
                    columns.RelativeColumn(2);
                    columns.RelativeColumn(1);
                    columns.RelativeColumn(4);
                });

                TableHeader(table, "Parque", "Cidade", "Motivos de exclusão");

                foreach (var result in results)
                {
                    BodyCell(table, result.ParkName);
                    BodyCell(table, result.City);
                    BodyCell(table,
                        result.ExclusionReasons.Count == 0
                            ? "Motivo não especificado."
                            : string.Join(" • ", result.ExclusionReasons));
                }
            });
        });
    }

    // =========================================================
    // 7. CRITÉRIOS AHP + DONUT + CONTRIBUIÇÕES
    // =========================================================

    private static void ComposeAHP(
        ColumnDescriptor column,
        SimulationOutcome outcome)
    {
        StartNewPage(column);

        var donutItems = outcome.Weights
            .Where(w => w.Weight > 0)
            .ToList();

        var donutTotal = donutItems.Sum(w => w.Weight);
        var hasDonut = donutItems.Count >= 2 && donutTotal > 0;

        // Título + CR + donut/legenda: sempre juntos
        KeepTogether(column, keepEntire: true, minSpace: 0, group =>
        {
            SectionTitle(group, "7. Critérios AHP");

            group.Item().Text(
                $"Rácio de consistência (CR): {FormatNumber(outcome.Consistency.ConsistencyRatio)} " +
                $"— {(outcome.Consistency.IsAcceptable ? "Consistência aceitável" : "Consistência acima do limite recomendado")}");

            if (hasDonut)
                ComposeWeightsDonut(group, donutItems, donutTotal);
        });

        // Tabela de pesos (cabeçalho repetido se atravessar páginas)
        column.Item().EnsureSpace(90).Table(table =>
        {
            table.ColumnsDefinition(columns =>
            {
                columns.RelativeColumn(3);
                columns.RelativeColumn(1);
                columns.RelativeColumn(1);
                columns.RelativeColumn(1);
            });

            TableHeader(table, "Critério", "Importância", "Peso", "Obrigatório");

            foreach (var weight in outcome.Weights)
            {
                BodyCell(table, weight.Name);
                BodyCell(table, weight.Importance.ToString(PtCulture));
                BodyCell(table, FormatNumber(weight.Weight));
                BodyCell(table, weight.IsMandatory ? "Sim" : "Não");
            }
        });

        // Contribuições: cada parque é um bloco (título + tabela).
        // Se duas tabelas não couberem juntas, a segunda vai para a página seguinte.
        foreach (var result in outcome.Results.OrderBy(r => r.Ranking ?? int.MaxValue))
        {
            var keep = result.Contributions.Count <= MaxKeepTogetherRows;

            KeepTogether(column, keepEntire: keep, minSpace: 120, group =>
            {
                group.Item()
                    .Text($"Contribuições — {result.ParkName}")
                    .SemiBold();

                if (result.Contributions.Count == 0)
                {
                    group.Item().Text("Sem contribuições disponíveis.");
                    return;
                }

                group.Item().Table(table =>
                {
                    table.ColumnsDefinition(columns =>
                    {
                        columns.RelativeColumn(3);
                        columns.RelativeColumn(1);
                        columns.RelativeColumn(1);
                    });

                    TableHeader(table, "Critério", "Prioridade local", "Contribuição ponderada");

                    foreach (var contribution in result.Contributions
                                 .OrderByDescending(c => c.WeightedContribution))
                    {
                        BodyCell(table, contribution.Name);
                        BodyCell(table, FormatNumber(contribution.LocalPriority));
                        BodyCell(table, FormatNumber(contribution.WeightedContribution));
                    }
                });
            });
        }
    }

    private static void ComposeWeightsDonut(
        ColumnDescriptor group,
        List<CriterionWeight> items,
        decimal total)
    {
        group.Item()
            .Text("Distribuição dos pesos dos critérios")
            .SemiBold();

        var svg = CreateDonutSvg(items, total);

        // Donut à esquerda e legenda à direita: ocupa muito menos altura
        group.Item().Row(row =>
        {
            row.ConstantItem(260)
                .Height(190)
                .Svg(svg)
                .FitArea();

            row.RelativeItem()
                .PaddingLeft(15)
                .AlignMiddle()
                .Column(legend =>
                {
                    legend.Spacing(3);

                    for (var i = 0; i < items.Count; i++)
                    {
                        var item = items[i];
                        var percentage = item.Weight / total * 100;
                        var color = ChartColors[i % ChartColors.Length];

                        legend.Item().Row(legendRow =>
                        {
                            legendRow.ConstantItem(12)
                                .Height(12)
                                .Background(color);

                            legendRow.RelativeItem()
                                .PaddingLeft(5)
                                .Text($"{item.Name}: {percentage.ToString("0.0", PtCulture)}%")
                                .FontSize(8);
                        });
                    }
                });
        });
    }

    private static string CreateDonutSvg(
        List<CriterionWeight> weights,
        decimal total)
    {
        const double width = 360;
        const double height = 220;
        const double centerX = 180;
        const double centerY = 110;
        const double radius = 78;
        const double innerRadius = 45;

        var builder = new StringBuilder();

        builder.Append($"""
                        <svg xmlns="http://www.w3.org/2000/svg"
                             width="{width}" height="{height}"
                             viewBox="0 0 {width} {height}">
                        """);

        var startAngle = -90.0;

        for (var i = 0; i < weights.Count; i++)
        {
            var weight = weights[i];
            var sweep = (double)(weight.Weight / total) * 360.0;

            // Evita um arco com exatamente 360 graus
            if (sweep >= 359.999)
                sweep = 359.99;

            var endAngle = startAngle + sweep;
            var color = ChartColors[i % ChartColors.Length];

            var startOuter = PointOnCircle(centerX, centerY, radius, startAngle);
            var endOuter = PointOnCircle(centerX, centerY, radius, endAngle);
            var startInner = PointOnCircle(centerX, centerY, innerRadius, startAngle);
            var endInner = PointOnCircle(centerX, centerY, innerRadius, endAngle);

            var largeArc = sweep > 180 ? 1 : 0;

            var path = $"""
                        M {startOuter.X} {startOuter.Y}
                        A {radius} {radius} 0 {largeArc} 1 {endOuter.X} {endOuter.Y}
                        L {endInner.X} {endInner.Y}
                        A {innerRadius} {innerRadius} 0 {largeArc} 0 {startInner.X} {startInner.Y}
                        Z
                        """;

            builder.Append($"""
                            <path d="{path}" fill="{color}" stroke="#FFFFFF" stroke-width="2"/>
                            """);

            startAngle = endAngle;
        }

        // Texto central
        builder.Append($"""
                        <text x="{centerX}" y="{centerY - 5}"
                              text-anchor="middle" font-family="Lato"
                              font-size="17" font-weight="bold" fill="#374151">
                            AHP
                        </text>
                        <text x="{centerX}" y="{centerY + 15}"
                              text-anchor="middle" font-family="Lato"
                              font-size="11" fill="#6B7280">
                            Pesos
                        </text>
                        """);

        builder.Append("</svg>");
        return builder.ToString();
    }

    private static (double X, double Y) PointOnCircle(
        double centerX,
        double centerY,
        double radius,
        double angleDegrees)
    {
        var radians = angleDegrees * Math.PI / 180.0;

        return (
            centerX + radius * Math.Cos(radians),
            centerY + radius * Math.Sin(radians)
        );
    }

    // =========================================================
    // GRÁFICO DE BARRAS REUTILIZÁVEL
    // (a paginação é decidida por quem o chama, via KeepTogether)
    // =========================================================

    private static void ComposeBarChart(
        ColumnDescriptor target,
        string title,
        IEnumerable<(string Label, decimal Value)> data,
        string barColor,
        Func<decimal, string> formatter)
    {
        var items = data.ToList();

        if (items.Count == 0)
            return;

        var maxValue = items.Max(item => item.Value);

        target.Item()
            .Border(1)
            .BorderColor(Colors.Grey.Lighten2)
            .Padding(10)
            .Column(chart =>
            {
                chart.Spacing(6);

                chart.Item().Text(title)
                    .SemiBold()
                    .FontSize(11);

                foreach (var item in items)
                {
                    var ratio = maxValue > 0
                        ? (float)(item.Value / maxValue)
                        : 0f;

                    ratio = Math.Clamp(ratio, 0f, 1f);
                    var barRatio = Math.Clamp(ratio, 0.02f, 0.98f);

                    chart.Item().Row(row =>
                    {
                        row.ConstantItem(125)
                            .PaddingRight(5)
                            .AlignMiddle()
                            .Text(item.Label)
                            .FontSize(8);

                        row.RelativeItem()
                            .AlignMiddle()
                            .Row(bar =>
                            {
                                bar.RelativeItem(barRatio)
                                    .Height(12)
                                    .Background(barColor);

                                bar.RelativeItem(1f - barRatio)
                                    .Height(12)
                                    .Background(Colors.Grey.Lighten3);
                            });

                        row.ConstantItem(65)
                            .PaddingLeft(5)
                            .AlignMiddle()
                            .Text(formatter(item.Value))
                            .FontSize(8);
                    });
                }
            });
    }

    // =========================================================
    // HELPERS DE TABELAS
    // =========================================================

    private static void InfoCell(
        TableDescriptor table,
        string label,
        string value)
    {
        table.Cell().Element(CellStyle)
            .Column(column =>
            {
                column.Item().Text(label).FontSize(8).SemiBold();
                column.Item().Text(value);
            });
    }

    /// <summary>
    /// Cabeçalho de tabela. Usa table.Header(...), por isso é repetido
    /// automaticamente no topo de cada página se a tabela for dividida.
    /// </summary>
    private static void TableHeader(TableDescriptor table, params string[] titles)
    {
        table.Header(header =>
        {
            foreach (var title in titles)
            {
                header.Cell()
                    .Element(HeaderStyle)
                    .Text(title)
                    .SemiBold();
            }
        });
    }

    private static IContainer HeaderStyle(IContainer container)
    {
        return container
            .Background(Colors.Grey.Lighten3)
            .BorderBottom(1)
            .BorderColor(Colors.Grey.Medium)
            .Padding(5);
    }

    private static void BodyCell(TableDescriptor table, string? text)
    {
        table.Cell().Element(CellStyle).Text(text ?? "-");
    }

    private static IContainer CellStyle(IContainer container)
    {
        return container
            .BorderBottom(0.5f)
            .BorderColor(Colors.Grey.Lighten2)
            .Padding(5)
            .AlignMiddle();
    }

    // =========================================================
    // FORMATAÇÃO
    // =========================================================

    private static string FormatCurrency(decimal? value)
    {
        return value.HasValue
            ? value.Value.ToString("C2", PtCulture)
            : "N/D";
    }

    private static string FormatCurrencyValue(decimal value)
    {
        return value.ToString("C0", PtCulture);
    }

    private static string FormatNumber(decimal value)
    {
        return value.ToString("0.####", PtCulture);
    }

    private static string Shorten(string text, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "-";

        return text.Length <= maxLength
            ? text
            : text[..(maxLength - 3)] + "...";
    }

    private static string EscapeXml(string text)
    {
        return text
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&apos;");
    }
}