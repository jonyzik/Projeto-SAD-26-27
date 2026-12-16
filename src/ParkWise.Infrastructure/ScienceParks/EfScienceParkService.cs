using Microsoft.EntityFrameworkCore;
using ParkWise.Application.ScienceParks;
using ParkWise.Core.Entities;
using ParkWise.Core.Enums;
using ParkWise.Infrastructure.Persistence;

namespace ParkWise.Infrastructure.ScienceParks;

public sealed class EfScienceParkService(IDbContextFactory<ParkWiseDbContext> contextFactory)
    : IScienceParkService, IScienceParkImporter
{
    private const string PriceNote = "Preço mensal por m² (€); a simulação calcula este critério a partir do preço.";

    public async Task<ScienceParkDetails?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var park = await context.TechnologyParks.AsNoTracking()
            .Include(item => item.Evaluations).ThenInclude(evaluation => evaluation.EvaluationCriterion)
            .AsSplitQuery()
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (park is null) return null;

        var scores = park.Evaluations
            .Where(evaluation => evaluation.EvaluationCriterion.Kind != CriterionKind.CompetitiveRentPerSquareMetre)
            .ToDictionary(evaluation => evaluation.EvaluationCriterion.Kind, evaluation => evaluation.Score);

        return new ScienceParkDetails(park.Id, park.Name, park.District, park.City, park.Address, park.Description,
            park.MonthlyRentPerSquareMetre, scores, park.CreatedAtUtc);
    }

    public async Task<ScienceParkSaveResult> CreateAsync(ScienceParkInput input, CancellationToken cancellationToken = default)
    {
        var errors = ScienceParkInputValidator.Validate(input);
        if (errors.Count > 0) return ScienceParkSaveResult.Failure(errors);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var name = input.Name.Trim();
        if (await context.TechnologyParks.AnyAsync(park => park.Name == name, cancellationToken))
            return ScienceParkSaveResult.Failure(["Já existe um parque com este nome."]);

        var park = new TechnologyPark { Id = Guid.NewGuid(), CreatedAtUtc = DateTime.UtcNow };
        Apply(park, input, await LoadCriterionIdsAsync(context, cancellationToken));
        context.TechnologyParks.Add(park);
        return await SaveAsync(context, park.Id, name, "Já existe um parque com este nome.", cancellationToken);
    }

    public async Task<ScienceParkSaveResult> UpdateAsync(Guid id, ScienceParkInput input, CancellationToken cancellationToken = default)
    {
        var errors = ScienceParkInputValidator.Validate(input);
        if (errors.Count > 0) return ScienceParkSaveResult.Failure(errors);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var park = await context.TechnologyParks.Include(item => item.Evaluations)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (park is null) return ScienceParkSaveResult.Failure(["Parque não encontrado."]);

        var name = input.Name.Trim();
        if (await context.TechnologyParks.AnyAsync(item => item.Name == name && item.Id != id, cancellationToken))
            return ScienceParkSaveResult.Failure(["Já existe outro parque com este nome."]);

        Apply(park, input, await LoadCriterionIdsAsync(context, cancellationToken));
        return await SaveAsync(context, park.Id, name, "Já existe outro parque com este nome.", cancellationToken);
    }

    public async Task<ScienceParkImportResult> ImportXmlAsync(Stream xml, CancellationToken cancellationToken = default)
    {
        var parsed = ScienceParkXmlParser.Parse(xml);
        if (parsed.Errors.Count > 0) return new ScienceParkImportResult(0, 0, parsed.Errors);

        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var criterionIds = await LoadCriterionIdsAsync(context, cancellationToken);
        var existing = await context.TechnologyParks.Include(park => park.Evaluations).ToListAsync(cancellationToken);
        var byName = existing.ToDictionary(park => park.Name, StringComparer.OrdinalIgnoreCase);

        int created = 0, updated = 0;
        foreach (var input in parsed.Parks)
        {
            var name = input.Name.Trim();
            if (byName.TryGetValue(name, out var park)) updated++;
            else
            {
                park = new TechnologyPark { Id = Guid.NewGuid(), CreatedAtUtc = DateTime.UtcNow };
                context.TechnologyParks.Add(park);
                byName[name] = park;
                created++;
            }
            Apply(park, input, criterionIds);
        }

        // Uma única gravação: ou entram todos os parques do ficheiro ou nenhum.
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            return new ScienceParkImportResult(0, 0,
                ["Não foi possível gravar a importação: alguém alterou os parques ao mesmo tempo (nomes repetidos). Tente novamente."]);
        }

        return new ScienceParkImportResult(created, updated, []);
    }

    // O AnyAsync prévio não é atómico: se dois pedidos criarem o mesmo nome em simultâneo, o índice único falha aqui.
    private async Task<ScienceParkSaveResult> SaveAsync(
        ParkWiseDbContext context, Guid id, string name, string duplicateMessage, CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
            return ScienceParkSaveResult.Success(id);
        }
        catch (DbUpdateException)
        {
            await using var checkContext = await contextFactory.CreateDbContextAsync(cancellationToken);
            if (await checkContext.TechnologyParks.AnyAsync(park => park.Name == name && park.Id != id, cancellationToken))
                return ScienceParkSaveResult.Failure([duplicateMessage]);
            throw;
        }
    }

    internal static async Task<Dictionary<CriterionKind, int>> LoadCriterionIdsAsync(
        ParkWiseDbContext context, CancellationToken cancellationToken)
    {
        var ids = await context.EvaluationCriteria.AsNoTracking()
            .ToDictionaryAsync(criterion => criterion.Kind, criterion => criterion.Id, cancellationToken);
        if (!ScienceParkInputValidator.ScoredCriteria.Append(CriterionKind.CompetitiveRentPerSquareMetre).All(ids.ContainsKey))
            throw new InvalidOperationException("Os critérios de avaliação não existem na base de dados. Aplique as migrações.");
        return ids;
    }

    private static void Apply(TechnologyPark park, ScienceParkInput input, IReadOnlyDictionary<CriterionKind, int> criterionIds)
    {
        park.Name = input.Name.Trim();
        park.District = input.District.Trim();
        park.City = input.City.Trim();
        park.Address = Clean(input.Address);
        park.Description = Clean(input.Description);
        park.MonthlyRentPerSquareMetre = input.MonthlyRentPerSquareMetre;
        if (input.Latitude.HasValue && input.Longitude.HasValue)
        {
            park.Latitude = input.Latitude;
            park.Longitude = input.Longitude;
        }

        foreach (var kind in ScienceParkInputValidator.ScoredCriteria)
            SetScore(park, criterionIds[kind], input.Scores[kind], null);

        // O nono critério fica registado para que o parque conte como «disponível para comparação» na dashboard.
        SetScore(park, criterionIds[CriterionKind.CompetitiveRentPerSquareMetre], input.MonthlyRentPerSquareMetre, PriceNote);
    }

    private static void SetScore(TechnologyPark park, int criterionId, decimal score, string? notes)
    {
        var evaluation = park.Evaluations.FirstOrDefault(item => item.EvaluationCriterionId == criterionId);
        if (evaluation is null)
            park.Evaluations.Add(new ParkEvaluation { Id = Guid.NewGuid(), EvaluationCriterionId = criterionId, Score = score, Notes = notes });
        else
        {
            evaluation.Score = score;
            evaluation.Notes = notes;
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
