using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CyberManagement.Infrastructure.Migrations;

public partial class AddRefundSourceSnapshot : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.AddColumn<string>(name: "RefundSourceSnapshot", table: "Payments", type: "nvarchar(max)", nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // The immutable source is financial evidence; do not silently discard it.
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM [Payments] WHERE [RefundSourceSnapshot] IS NOT NULL)
                THROW 51026, 'Cannot discard persisted refund source snapshots.', 1;
            """);
        migrationBuilder.DropColumn(name: "RefundSourceSnapshot", table: "Payments");
    }
}
