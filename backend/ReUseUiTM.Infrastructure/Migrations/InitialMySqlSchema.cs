using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace ReUseUiTM.Infrastructure.Migrations;

[DbContext(typeof(ReUseDbContext))]
[Migration("20261125000100_InitialMySqlSchema")]
public sealed class InitialMySqlSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Prior local installations created this schema with EnsureCreated.
        // Adopt their tables in place and create missing tables on fresh databases.
        migrationBuilder.Sql("""
            CREATE TABLE IF NOT EXISTS `Accounts` (
                `Id` char(36) NOT NULL PRIMARY KEY,
                `Email` varchar(254) NOT NULL,
                `DisplayName` longtext NOT NULL,
                `PasswordHash` longtext NOT NULL,
                UNIQUE KEY `IX_Accounts_Email` (`Email`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
            """);
        migrationBuilder.Sql("""
            CREATE TABLE IF NOT EXISTS `Listings` (
                `Id` int NOT NULL AUTO_INCREMENT PRIMARY KEY,
                `OwnerId` char(36) NULL,
                `Title` varchar(150) NOT NULL,
                `Description` varchar(2000) NOT NULL,
                `Category` longtext NOT NULL,
                `Condition` longtext NOT NULL,
                `SharingType` longtext NOT NULL,
                `OwnerName` longtext NOT NULL,
                `Campus` longtext NOT NULL,
                `ImageUrl` longtext NOT NULL,
                `IsAvailable` tinyint(1) NOT NULL,
                `CreatedAtUtc` datetime(6) NOT NULL
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
            """);
        migrationBuilder.Sql("""
            CREATE TABLE IF NOT EXISTS `SharingRequests` (
                `Id` int NOT NULL AUTO_INCREMENT PRIMARY KEY,
                `ListingId` int NOT NULL,
                `OwnerId` char(36) NOT NULL,
                `RequesterId` char(36) NOT NULL,
                `SharingType` longtext NOT NULL,
                `Status` longtext NOT NULL,
                `CollectionPlan` longtext NULL,
                `Rating` int NULL,
                `Feedback` longtext NULL,
                `UpdatedAtUtc` datetime(6) NOT NULL,
                UNIQUE KEY `IX_SharingRequests_ListingId_RequesterId` (`ListingId`, `RequesterId`)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("This baseline can adopt existing tables. Reverting it could delete pre-existing records.");
}
