using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AiGatewayOrchestrator.Infrastructure.Migrations;

/// <inheritdoc />
public partial class AddGatewayEnabled : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "Enabled",
            table: "GatewayConfigurations",
            type: "boolean",
            nullable: false,
            defaultValue: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "Enabled",
            table: "GatewayConfigurations");
    }
}
