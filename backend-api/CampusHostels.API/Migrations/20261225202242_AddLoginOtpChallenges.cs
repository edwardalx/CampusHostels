using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CampusHostels.API.Migrations;

/// <inheritdoc />
public partial class _20261225202242_AddLoginOtpChallenges : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "LoginOtpChallenges",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ChallengeId = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<int>(type: "integer", nullable: false),
                CodeHash = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                ExpiresAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Used = table.Column<bool>(type: "boolean", nullable: false, defaultValue: false),
                Attempts = table.Column<int>(type: "integer", nullable: false),
                SendCount = table.Column<int>(type: "integer", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                SentAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LoginOtpChallenges", x => x.Id);
                table.ForeignKey(
                    name: "FK_LoginOtpChallenges_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_LoginOtpChallenges_ChallengeId",
            table: "LoginOtpChallenges",
            column: "ChallengeId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_LoginOtpChallenges_UserId_Used",
            table: "LoginOtpChallenges",
            columns: new[] { "UserId", "Used" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "LoginOtpChallenges");
    }
}
