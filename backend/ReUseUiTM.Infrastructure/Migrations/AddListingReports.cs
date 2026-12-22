using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ReUseUiTM.Infrastructure.Migrations;

[DbContext(typeof(ReUseDbContext))]
[Migration("20261126000100_AddListingReports")]
public sealed class AddListingReports : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE IF NOT EXISTS ListingReports (
            Id int NOT NULL AUTO_INCREMENT PRIMARY KEY,
            ListingId int NOT NULL,
            ReporterId char(36) NOT NULL,
            Reason varchar(500) NOT NULL,
            Status varchar(16) NOT NULL,
            CreatedAtUtc datetime(6) NOT NULL,
            ReviewedBy char(36) NULL,
            ReviewedAtUtc datetime(6) NULL,
            UNIQUE KEY IX_ListingReports_ListingId_ReporterId (ListingId, ReporterId)
        ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Rolling back would remove moderation records.");
}
