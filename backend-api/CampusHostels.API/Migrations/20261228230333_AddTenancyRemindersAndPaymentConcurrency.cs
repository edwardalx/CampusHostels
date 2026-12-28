using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CampusHostels.API.Migrations;

/// <inheritdoc />
public partial class _20261228230333_AddTenancyRemindersAndPaymentConcurrency : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "ConcurrencyStamp",
            table: "Payments",
            type: "uuid",
            nullable: false,
            defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

        migrationBuilder.CreateTable(
            name: "TenancyReminders",
            columns: table => new
            {
                Id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                TenancyAgreementId = table.Column<int>(type: "integer", nullable: false),
                DaysBefore = table.Column<int>(type: "integer", nullable: false),
                SentAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_TenancyReminders", x => x.Id);
                table.ForeignKey(
                    name: "FK_TenancyReminders_TenancyAgreements_TenancyAgreementId",
                    column: x => x.TenancyAgreementId,
                    principalTable: "TenancyAgreements",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_TenancyAgreements_IsActive_ContractEndDate",
            table: "TenancyAgreements",
            columns: new[] { "IsActive", "ContractEndDate" });

        migrationBuilder.CreateIndex(
            name: "IX_TenancyReminders_TenancyAgreementId_DaysBefore",
            table: "TenancyReminders",
            columns: new[] { "TenancyAgreementId", "DaysBefore" },
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "TenancyReminders");

        migrationBuilder.DropIndex(
            name: "IX_TenancyAgreements_IsActive_ContractEndDate",
            table: "TenancyAgreements");

        migrationBuilder.DropColumn(
            name: "ConcurrencyStamp",
            table: "Payments");
    }
}
