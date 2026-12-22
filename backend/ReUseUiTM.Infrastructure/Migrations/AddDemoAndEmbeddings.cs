using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ReUseUiTM.Infrastructure.Migrations;

[DbContext(typeof(ReUseDbContext))]
[Migration("20261126000800_AddDemoAndEmbeddings")]
public sealed class AddDemoAndEmbeddings : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE Listings ADD COLUMN IsDemo tinyint(1) NOT NULL DEFAULT 0,
                ADD COLUMN EmbeddingJson json NULL, ADD COLUMN EmbeddingModel varchar(100) NULL,
                ADD COLUMN EmbeddedAtUtc datetime(6) NULL;
            """);
        migrationBuilder.Sql("UPDATE Listings SET IsDemo = 1 WHERE OwnerId IS NULL AND Id BETWEEN 1 AND 4;");
        migrationBuilder.Sql("ALTER TABLE SharingRequests ADD COLUMN IsDemo tinyint(1) NOT NULL DEFAULT 0;");
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Rolling back would discard demo labels and embeddings.");
}
