using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ReUseUiTM.Infrastructure.Migrations;

[DbContext(typeof(ReUseDbContext))]
[Migration("20261126000300_AddEstimatedSavings")]
public sealed class AddEstimatedSavings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE Listings ADD COLUMN EstimatedValueRm decimal(10,2) NULL;");
        migrationBuilder.Sql("ALTER TABLE SharingRequests ADD COLUMN EstimatedSavingsRm decimal(10,2) NULL;");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Rolling back would remove recorded estimates.");
}
