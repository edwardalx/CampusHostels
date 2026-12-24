using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CampusHostels.API.Migrations;

/// <inheritdoc />
public partial class _20261224211004_AddManagerAuditLocationAndTokenVersion : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "TokenVersion",
            table: "Managers",
            type: "integer",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<double>(
            name: "Latitude",
            table: "AuthAuditEvents",
            type: "double precision",
            nullable: true);

        migrationBuilder.AddColumn<double>(
            name: "Longitude",
            table: "AuthAuditEvents",
            type: "double precision",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "TokenVersion",
            table: "Managers");

        migrationBuilder.DropColumn(
            name: "Latitude",
            table: "AuthAuditEvents");

        migrationBuilder.DropColumn(
            name: "Longitude",
            table: "AuthAuditEvents");
    }
}
