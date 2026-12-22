using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ReUseUiTM.Infrastructure.Migrations;

[DbContext(typeof(ReUseDbContext))]
[Migration("20261126000600_AddOfferedItem")]
public sealed class AddOfferedItem : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("ALTER TABLE SharingRequests ADD COLUMN OfferedItemId int NULL;");
        migrationBuilder.Sql("""
            CREATE TABLE RequestAuditEntries (
                Id int NOT NULL AUTO_INCREMENT PRIMARY KEY,
                RequestId int NOT NULL, ActorId char(36) NOT NULL,
                Status varchar(20) NOT NULL, CreatedAtUtc datetime(6) NOT NULL
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Rolling back would remove exchange details.");
}
