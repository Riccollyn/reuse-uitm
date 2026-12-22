using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ReUseUiTM.Infrastructure.Migrations;

[DbContext(typeof(ReUseDbContext))]
[Migration("20261126000200_AddAccountModeration")]
public sealed class AddAccountModeration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE Accounts ADD COLUMN IsSuspended tinyint(1) NOT NULL DEFAULT 0,
                ADD COLUMN SessionVersion int NOT NULL DEFAULT 0;
            """);
        migrationBuilder.Sql("""
            CREATE TABLE AccountModerationEvents (
                Id int NOT NULL AUTO_INCREMENT PRIMARY KEY,
                AccountId char(36) NOT NULL, AdminId char(36) NOT NULL,
                Suspended tinyint(1) NOT NULL, CreatedAtUtc datetime(6) NOT NULL
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Rolling back would erase account moderation history.");
}
