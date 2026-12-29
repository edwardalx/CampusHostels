using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CampusHostels.API.Migrations;

/// <inheritdoc />
public partial class _20261229230608_AddPropertyContactNumbers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ContactPhone",
            table: "Properties",
            type: "text",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "WhatsAppNumber",
            table: "Properties",
            type: "text",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ContactPhone",
            table: "Properties");

        migrationBuilder.DropColumn(
            name: "WhatsAppNumber",
            table: "Properties");
    }
}
