using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CyberManagement.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddTournamentCancellation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "FullRefundBeforeUtc",
                table: "Tournaments",
                type: "datetime2",
                nullable: false,
                defaultValue: new DateTime(1, 1, 1, 0, 0, 0, 0, DateTimeKind.Unspecified));

            migrationBuilder.Sql("UPDATE [Tournaments] SET [FullRefundBeforeUtc] = [RegistrationEnd];");

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "TournamentRegistrations",
                type: "nvarchar(250)",
                maxLength: 250,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "CancelledAtUtc",
                table: "TournamentRegistrations",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FeeRefunded",
                table: "TournamentRegistrations",
                type: "decimal(18,0)",
                precision: 18,
                scale: 0,
                nullable: true);

            migrationBuilder.AddColumn<byte[]>(
                name: "Version",
                table: "TournamentRegistrations",
                type: "rowversion",
                rowVersion: true,
                nullable: false,
                defaultValue: new byte[0]);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF EXISTS (SELECT 1 FROM [TournamentRegistrations] WHERE [CancelledAtUtc] IS NOT NULL OR [FeeRefunded] IS NOT NULL) THROW 51000, 'Tournament cancellation history exists.', 1;");
            migrationBuilder.DropColumn(
                name: "FullRefundBeforeUtc",
                table: "Tournaments");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "TournamentRegistrations");

            migrationBuilder.DropColumn(
                name: "CancelledAtUtc",
                table: "TournamentRegistrations");

            migrationBuilder.DropColumn(
                name: "FeeRefunded",
                table: "TournamentRegistrations");

            migrationBuilder.DropColumn(
                name: "Version",
                table: "TournamentRegistrations");
        }
    }
}
