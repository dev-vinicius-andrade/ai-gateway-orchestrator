using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiGatewayOrchestrator.Infrastructure.Migrations;

/// <inheritdoc />
public partial class AddGatewayHealthAndRelayEvents : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "GatewayHealth",
            columns: table => new
            {
                GatewayId = table.Column<Guid>(type: "uuid", nullable: false),
                ConsecutiveFailures = table.Column<int>(type: "integer", nullable: false),
                TripCount = table.Column<int>(type: "integer", nullable: false),
                DownUntil = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                LastTripAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                LastFailureAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                LastFailureReason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                LastSuccessAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                Consecutive502 = table.Column<int>(type: "integer", nullable: false),
                SessionGeneration = table.Column<int>(type: "integer", nullable: false, defaultValue: 0)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GatewayHealth", x => x.GatewayId);
                table.ForeignKey(
                    name: "FK_GatewayHealth_GatewayConfigurations_GatewayId",
                    column: x => x.GatewayId,
                    principalTable: "GatewayConfigurations",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "RelayEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                SessionKey = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                RequestId = table.Column<Guid>(type: "uuid", nullable: false),
                OccurredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                Kind = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                GatewayId = table.Column<Guid>(type: "uuid", nullable: true),
                GatewayName = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                Detail = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                Model = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                InputTokens = table.Column<int>(type: "integer", nullable: true),
                OutputTokens = table.Column<int>(type: "integer", nullable: true),
                PromptPreview = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RelayEvents", x => x.Id);
            });

        migrationBuilder.CreateIndex(
            name: "IX_RelayEvents_OccurredAt",
            table: "RelayEvents",
            column: "OccurredAt");

        migrationBuilder.CreateIndex(
            name: "IX_RelayEvents_SessionKey_OccurredAt",
            table: "RelayEvents",
            columns: new[] { "SessionKey", "OccurredAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "GatewayHealth");

        migrationBuilder.DropTable(
            name: "RelayEvents");
    }
}
