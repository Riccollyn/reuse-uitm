using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ReUseUiTM.Infrastructure.Migrations;

[DbContext(typeof(ReUseDbContext))]
[Migration("20261222000100_AddStoredListingPhotos")]
public sealed class AddStoredListingPhotos : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.CreateTable(
            name: "StoredListingPhotos",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "char(36)", nullable: false),
                Content = table.Column<byte[]>(type: "longblob", nullable: false),
                ByteLength = table.Column<int>(type: "int", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_StoredListingPhotos", photo => photo.Id));

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Rolling back would discard uploaded listing photos.");
}
