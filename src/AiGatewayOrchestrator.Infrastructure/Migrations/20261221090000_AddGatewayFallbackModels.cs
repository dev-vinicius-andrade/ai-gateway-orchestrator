using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiGatewayOrchestrator.Infrastructure.Migrations;

/// <inheritdoc />
public partial class AddGatewayFallbackModels : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Existing gateways start without fallback models.
        migrationBuilder.AddColumn<List<string>>(
            name: "FallbackModelIds",
            table: "GatewayConfigurations",
            type: "text[]",
            nullable: false,
            defaultValue: new List<string>());
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "FallbackModelIds",
            table: "GatewayConfigurations");
    }
}
