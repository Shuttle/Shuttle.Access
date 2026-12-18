using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shuttle.Access.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class GeneratedPasswordDropOAuthGrant_Migration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // generated passwords were held in plaintext; they are no longer persisted anywhere
            migrationBuilder.DropColumn(
                name: "GeneratedPassword",
                schema: "access",
                table: "Identity");

            migrationBuilder.CreateTable(
                name: "OAuthGrant",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    CodeChallenge = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    CodeVerifier = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Data = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    DateRegistered = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiryDate = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ProviderName = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OAuthGrant", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_OAuthGrant_ExpiryDate",
                schema: "access",
                table: "OAuthGrant",
                column: "ExpiryDate");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "OAuthGrant",
                schema: "access");

            // the plaintext values are not restored
            migrationBuilder.AddColumn<string>(
                name: "GeneratedPassword",
                schema: "access",
                table: "Identity",
                type: "nvarchar(65)",
                maxLength: 65,
                nullable: true);
        }
    }
}
