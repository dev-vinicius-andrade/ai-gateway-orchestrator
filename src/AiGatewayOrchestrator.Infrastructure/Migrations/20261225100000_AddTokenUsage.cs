using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiGatewayOrchestrator.Infrastructure.Migrations;

/// <inheritdoc />
public partial class AddTokenUsage : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Existing history rows keep null: their input and cache tokens were never recorded.
        migrationBuilder.AddColumn<int>(
            name: "CacheReadTokens",
            table: "RoutingHistoryEntries",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "CacheWriteTokens",
            table: "RoutingHistoryEntries",
            type: "integer",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "InputTokens",
            table: "RoutingHistoryEntries",
            type: "integer",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "GatewayUsageDaily",
            columns: table => new
            {
                Day = table.Column<DateOnly>(type: "date", nullable: false),
                GatewayId = table.Column<Guid>(type: "uuid", nullable: false),
                ModelId = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                GatewayName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Requests = table.Column<long>(type: "bigint", nullable: false),
                InputTokens = table.Column<long>(type: "bigint", nullable: false),
                CacheReadTokens = table.Column<long>(type: "bigint", nullable: false),
                CacheWriteTokens = table.Column<long>(type: "bigint", nullable: false),
                OutputTokens = table.Column<long>(type: "bigint", nullable: false),
                UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GatewayUsageDaily", x => new { x.Day, x.GatewayId, x.ModelId });
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "GatewayUsageDaily");

        migrationBuilder.DropColumn(
            name: "CacheReadTokens",
            table: "RoutingHistoryEntries");

        migrationBuilder.DropColumn(
            name: "CacheWriteTokens",
            table: "RoutingHistoryEntries");

        migrationBuilder.DropColumn(
            name: "InputTokens",
            table: "RoutingHistoryEntries");
    }
}
