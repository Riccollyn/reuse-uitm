using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ReUseUiTM.Infrastructure.Migrations;

[DbContext(typeof(ReUseDbContext))]
[Migration("20261126000700_AddHandoverAndWithdrawal")]
public sealed class AddHandoverAndWithdrawal : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE Listings ADD COLUMN IsWithdrawn tinyint(1) NOT NULL DEFAULT 0;");
        migrationBuilder.Sql("""
            ALTER TABLE SharingRequests ADD COLUMN OwnerHandoverAtUtc datetime(6) NULL,
                ADD COLUMN RequesterHandoverAtUtc datetime(6) NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Rolling back would discard handover and withdrawal records.");
}
