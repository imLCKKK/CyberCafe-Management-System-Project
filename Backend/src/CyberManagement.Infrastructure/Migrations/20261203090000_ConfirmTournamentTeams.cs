using Microsoft.EntityFrameworkCore.Migrations;

namespace CyberManagement.Infrastructure.Migrations;

public partial class ConfirmTournamentTeams : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(name: "PlanSnapshot", table: "Tournaments", type: "nvarchar(max)", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [Tournaments] WHERE [PlanSnapshot] IS NOT NULL) THROW 51000, 'Confirmed team snapshots exist.', 1;");
        migrationBuilder.DropColumn(name: "PlanSnapshot", table: "Tournaments");
    }
}
