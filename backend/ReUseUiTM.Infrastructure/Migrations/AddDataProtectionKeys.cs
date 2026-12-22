using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ReUseUiTM.Infrastructure.Migrations;

[DbContext(typeof(ReUseDbContext))]
[Migration("20261222000200_AddDataProtectionKeys")]
public sealed class AddDataProtectionKeys : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql("""
            CREATE TABLE IF NOT EXISTS DataProtectionKeys (
                Id int NOT NULL AUTO_INCREMENT PRIMARY KEY,
                FriendlyName longtext NULL,
                Xml longtext NULL
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
            """);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Rolling back would discard session protection keys.");
}
