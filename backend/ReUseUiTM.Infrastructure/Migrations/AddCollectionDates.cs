using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ReUseUiTM.Infrastructure.Migrations;

[DbContext(typeof(ReUseDbContext))]
[Migration("20261126000400_AddCollectionDates")]
public sealed class AddCollectionDates : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE SharingRequests ADD COLUMN CollectionAtUtc datetime(6) NULL,
            ADD COLUMN ReturnDueAtUtc datetime(6) NULL;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Rolling back would remove agreed collection and return dates.");
}
