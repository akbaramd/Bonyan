using BlazimumTemplate.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace BlazimumTemplate.Infrastructure.Data;

public sealed class BlazimumTemplateDbContextFactory
    : IDesignTimeDbContextFactory<BlazimumTemplateDbContext>
{
    public BlazimumTemplateDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<BlazimumTemplateDbContext>();
        optionsBuilder.UseSqlServer(BlazimumTemplateInfrastructureModule.DevelopmentConnectionString);

        return new BlazimumTemplateDbContext(optionsBuilder.Options);
    }
}
