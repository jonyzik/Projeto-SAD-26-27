using Microsoft.EntityFrameworkCore;
using ParkWise.Application.ScienceParks;
using ParkWise.Infrastructure.Persistence;

namespace ParkWise.Infrastructure.ScienceParks;

/// <summary>Catálogo real para a pesquisa, detalhes e comparação; substitui o catálogo fictício quando há ligação SQL Server.</summary>
public sealed class EfScienceParkCatalog(IDbContextFactory<ParkWiseDbContext> contextFactory) : IScienceParkCatalog
{
    public async Task<ScienceParkCatalogData> LoadAsync(CancellationToken cancellationToken = default)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken);
        var parks = await context.TechnologyParks.AsNoTracking()
            .Include(park => park.Evaluations).ThenInclude(evaluation => evaluation.EvaluationCriterion)
            .AsSplitQuery()
            .OrderBy(park => park.Name)
            .ToListAsync(cancellationToken);

        var data = parks.Select(park => new SciencePark(
            park.Id, park.Name, park.City, park.Description ?? string.Empty, park.MonthlyRentPerSquareMetre,
            ScienceParkInputValidator.ScoredCriteria.ToDictionary(
                kind => kind,
                kind => park.Evaluations.Any(evaluation => evaluation.EvaluationCriterion.Kind == kind && evaluation.Score > 0)),
            Coordinates: park.Latitude is { } latitude && park.Longitude is { } longitude
                ? new ScienceParkCoordinates(latitude, longitude)
                : null,
            District: park.District)).ToArray();

        return new ScienceParkCatalogData(data, IsDemonstration: false);
    }
}
