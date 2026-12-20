using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shuttle.Access.SqlServer.Migrations
{
    /// <inheritdoc />
    public partial class IdentitySignInMethods_Migration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // existing identities allow OAuth | OpenId (`Identity.DefaultSignInMethods`): Password has to be allowed explicitly
            migrationBuilder.AddColumn<int>(
                name: "SignInMethods",
                schema: "access",
                table: "Identity",
                type: "int",
                nullable: false,
                defaultValue: 6);

            migrationBuilder.CreateTable(
                name: "IdentityExternalLogin",
                schema: "access",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    IdentityId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    LinkedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Method = table.Column<int>(type: "int", nullable: false),
                    Provider = table.Column<string>(type: "nvarchar(400)", maxLength: 400, nullable: false),
                    Subject = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IdentityExternalLogin", x => x.Id);
                    table.ForeignKey(
                        name: "FK_IdentityExternalLogin_Identity_IdentityId",
                        column: x => x.IdentityId,
                        principalSchema: "access",
                        principalTable: "Identity",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_IdentityExternalLogin_IdentityId",
                schema: "access",
                table: "IdentityExternalLogin",
                column: "IdentityId");

            migrationBuilder.CreateIndex(
                name: "UX_IdentityExternalLogin_Method_Provider_Subject",
                schema: "access",
                table: "IdentityExternalLogin",
                columns: new[] { "Method", "Provider", "Subject" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IdentityExternalLogin",
                schema: "access");

            migrationBuilder.DropColumn(
                name: "SignInMethods",
                schema: "access",
                table: "Identity");
        }
    }
}
