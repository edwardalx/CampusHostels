using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace CampusHostels.API.Migrations;

/// <inheritdoc />
public partial class _20261223234813_AddAuthAuditEvents : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "AuthAuditEvents",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                ActorType = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                ActorId = table.Column<Guid>(type: "uuid", nullable: true),
                LoginIdentifier = table.Column<string>(type: "character varying(254)", maxLength: 254, nullable: true),
                Action = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                Method = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                FailureCode = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                IpAddress = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                UserAgent = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                OccurredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_AuthAuditEvents", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_AuthAuditEvents_ActorType_OccurredAt",
            table: "AuthAuditEvents",
            columns: new[] { "ActorType", "OccurredAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "AuthAuditEvents");
    }
}
