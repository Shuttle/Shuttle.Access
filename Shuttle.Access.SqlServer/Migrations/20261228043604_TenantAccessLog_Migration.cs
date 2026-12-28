using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shuttle.Access.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class TenantAccessLog_Migration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TenantAccessLog",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AccessedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    TenantId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Application = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    TenantAccessGrantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    TicketReference = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    IdentityId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IdentityName = table.Column<string>(type: "nvarchar(320)", maxLength: 320, nullable: false),
                    Operation = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
                    Scope = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    IsWrite = table.Column<bool>(type: "bit", nullable: false),
                    Outcome = table.Column<int>(type: "int", nullable: false),
                    FilterNames = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    RecordIds = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    RecordCount = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TenantAccessLog", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TenantAccessLog_AccessedAt",
                schema: "access",
                table: "TenantAccessLog",
                column: "AccessedAt");

            migrationBuilder.CreateIndex(
                name: "IX_TenantAccessLog_TenantAccessGrantId_AccessedAt",
                schema: "access",
                table: "TenantAccessLog",
                columns: new[] { "TenantAccessGrantId", "AccessedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_TenantAccessLog_TenantId_AccessedAt",
                schema: "access",
                table: "TenantAccessLog",
                columns: new[] { "TenantId", "AccessedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TenantAccessLog",
                schema: "access");
        }
    }
}
