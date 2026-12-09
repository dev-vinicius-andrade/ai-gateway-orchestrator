using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiGatewayOrchestrator.Infrastructure.Migrations;

/// <inheritdoc />
public partial class _20261209040042_AddRoutingHistory : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "RoutingHistoryEntries",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                OccurredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Outcome = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                ServedByGatewayId = table.Column<Guid>(type: "uuid", nullable: true),
                ServedByGatewayName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                ModelUsed = table.Column<string>(type: "text", nullable: true),
                TokensUsed = table.Column<int>(type: "integer", nullable: true),
                DurationMs = table.Column<long>(type: "bigint", nullable: false),
                AttemptsJson = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RoutingHistoryEntries", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_RoutingHistoryEntries_OccurredAt",
            table: "RoutingHistoryEntries",
            column: "OccurredAt");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "RoutingHistoryEntries");
    }
}
