using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace ParkWise.Infrastructure.Persistence;

public sealed class ParkWiseDbContextFactory : IDesignTimeDbContextFactory<ParkWiseDbContext>
{
    public ParkWiseDbContext CreateDbContext(string[] args)
    {
        var connectionString =
            Environment.GetEnvironmentVariable("PARKWISE_SQLSERVER_CONNECTION")
            ?? "Server=.\\SQLEXPRESS;Database=ParkWise;Trusted_Connection=True;TrustServerCertificate=True;";

        var optionsBuilder = new DbContextOptionsBuilder<ParkWiseDbContext>();
        optionsBuilder.UseSqlServer(connectionString);

        return new ParkWiseDbContext(optionsBuilder.Options);
    }
}