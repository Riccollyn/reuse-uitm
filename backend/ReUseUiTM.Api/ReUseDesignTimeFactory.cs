using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using ReUseUiTM.Infrastructure;

public sealed class ReUseDesignTimeFactory : IDesignTimeDbContextFactory<ReUseDbContext>
{
    public ReUseDbContext CreateDbContext(string[] args)
    {
        // EF's model commands only need the provider. This placeholder cannot authenticate.
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__MySql")
            ?? "Server=127.0.0.1;Database=reuse_uitm;User ID=design_time";
        return new ReUseDbContext(new DbContextOptionsBuilder<ReUseDbContext>().UseMySQL(connection).Options);
    }
}
