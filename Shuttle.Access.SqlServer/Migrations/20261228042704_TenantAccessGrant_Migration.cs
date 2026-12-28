using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shuttle.Access.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class TenantAccessGrant_Migration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TenantAccessGrant",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Type = table.Column<int>(type: "int", nullable: false),
                    Application = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TicketReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Scopes = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    IsWriteAllowed = table.Column<bool>(type: "bit", nullable: false),
                    DurationHours = table.Column<int>(type: "int", nullable: false),
                    RequestedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RequestedBy = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: true),
                    LapsesAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    GrantedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    GrantedBy = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: true),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DeclinedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    DeclinedBy = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: true),
                    RevokedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    RevokedBy = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: true),
                    Category = table.Column<int>(type: "int", nullable: true),
                    IsUnapproved = table.Column<bool>(type: "bit", nullable: false),
                    LegalBasis = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    LegalBasisConfirmedBy = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: true),
                    NotificationReleasedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    NotificationReleasedBy = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: true),
                    ReviewDueAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReviewAlertedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReviewedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ReviewedBy = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: true),
                    ReviewOutcome = table.Column<int>(type: "int", nullable: true),
                    ReviewNotes = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantAccessGrant", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "TenantAccessScope",
                schema: "access",
                columns: table => new
                {
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Application = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Description = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    IsWriteAvailable = table.Column<bool>(type: "bit", nullable: false),
                    IdentityId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantAccessScope", x => x.Name);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TenantAccessGrant_TenantId_ExpiresAt",
                schema: "access",
                table: "TenantAccessGrant",
                columns: new[] { "TenantId", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TenantAccessScope_IdentityId_Application",
                schema: "access",
                table: "TenantAccessScope",
                columns: new[] { "IdentityId", "Application" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantAccessGrant",
                schema: "access");

            migrationBuilder.DropTable(
                name: "TenantAccessScope",
                schema: "access");
        }
    }
}
