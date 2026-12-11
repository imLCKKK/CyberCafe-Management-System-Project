using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CyberManagement.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderCancellationRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ReplacementOfRefundId",
                table: "Payments",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CancelReason",
                table: "OrderDetails",
                type: "nvarchar(250)",
                maxLength: 250,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "OrderCancellationRequests",
                columns: table => new
                {
                    CancellationRequestId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    OrderId = table.Column<int>(type: "int", nullable: false),
                    ActorType = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    ActorId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false, defaultValue: "Pending"),
                    Reason = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: false),
                    ResolutionReason = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true),
                    RequestedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ResolvedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    ResolvedByEmployeeId = table.Column<int>(type: "int", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderCancellationRequests", x => x.CancellationRequestId);
                    table.CheckConstraint("CK_OrderCancellationRequests_Actor", "[ActorType] IN ('Staff','Customer') AND [ActorId] > 0");
                    table.CheckConstraint("CK_OrderCancellationRequests_Reason", "LEN(LTRIM(RTRIM([Reason]))) > 0");
                    table.CheckConstraint("CK_OrderCancellationRequests_Status", "[Status] IN ('Pending','Approved','Rejected')");
                    table.ForeignKey(
                        name: "FK_OrderCancellationRequests_Employees_ResolvedByEmployeeId",
                        column: x => x.ResolvedByEmployeeId,
                        principalTable: "Employees",
                        principalColumn: "EmployeeId");
                    table.ForeignKey(
                        name: "FK_OrderCancellationRequests_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "OrderId");
                });

            migrationBuilder.CreateTable(
                name: "OrderCancellationRequestItems",
                columns: table => new
                {
                    CancellationRequestItemId = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CancellationRequestId = table.Column<int>(type: "int", nullable: false),
                    OrderDetailId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_OrderCancellationRequestItems", x => x.CancellationRequestItemId);
                    table.CheckConstraint("CK_OrderCancellationRequestItems_Values", "[OrderDetailId] > 0");
                    table.ForeignKey(
                        name: "FK_OrderCancellationRequestItems_OrderCancellationRequests_CancellationRequestId",
                        column: x => x.CancellationRequestId,
                        principalTable: "OrderCancellationRequests",
                        principalColumn: "CancellationRequestId",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_OrderCancellationRequestItems_OrderDetails_OrderDetailId",
                        column: x => x.OrderDetailId,
                        principalTable: "OrderDetails",
                        principalColumn: "OrderDetailId");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Payments_ReplacementOfRefundId",
                table: "Payments",
                column: "ReplacementOfRefundId",
                unique: true,
                filter: "[ReplacementOfRefundId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_Payments_Replacement",
                table: "Payments",
                sql: "[ReplacementOfRefundId] IS NULL OR ([Type] = 'Refund' AND [Method] = 'ZaloPay' AND [ReplacementOfRefundId] <> [PaymentId])");

            migrationBuilder.CreateIndex(
                name: "IX_OrderCancellationRequestItems_CancellationRequestId_OrderDetailId",
                table: "OrderCancellationRequestItems",
                columns: new[] { "CancellationRequestId", "OrderDetailId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderCancellationRequestItems_OrderDetailId",
                table: "OrderCancellationRequestItems",
                column: "OrderDetailId");

            migrationBuilder.CreateIndex(
                name: "IX_OrderCancellationRequests_OrderId_Status",
                table: "OrderCancellationRequests",
                columns: new[] { "OrderId", "Status" },
                filter: "[Status] = 'Pending'");

            migrationBuilder.CreateIndex(
                name: "IX_OrderCancellationRequests_ResolvedByEmployeeId",
                table: "OrderCancellationRequests",
                column: "ResolvedByEmployeeId");

            migrationBuilder.AddForeignKey(
                name: "FK_Payments_Payments_ReplacementOfRefundId",
                table: "Payments",
                column: "ReplacementOfRefundId",
                principalTable: "Payments",
                principalColumn: "PaymentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Hủy/hoàn đã ghi vào lịch sử đơn và tiền: không cho xoá âm thầm.
            // Ngoài ra, hạ cấp sẽ xoá luôn cột CancelReason/ReplacementOfRefundId mà các khoản thu
            // ZaloPay đã ghi vẫn cần, nên từ chối khi còn bất kỳ khoản thu đã ghi nhận nào.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [OrderCancellationRequests])
                    OR EXISTS (SELECT 1 FROM [Payments] WHERE [ReplacementOfRefundId] IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM [OrderDetails] WHERE [CancelReason] IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM [ZaloPayIntents] WHERE [AppliedAtUtc] IS NOT NULL
                        OR [WalletTransactionId] IS NOT NULL OR [PaymentId] IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM [Payments] WHERE [ZaloPayIntentId] IS NOT NULL)
                    THROW 51023, 'Cannot discard order cancellation requests, refund replacements or cancel reasons.', 1;
                """);

            migrationBuilder.DropForeignKey(
                name: "FK_Payments_Payments_ReplacementOfRefundId",
                table: "Payments");

            migrationBuilder.DropTable(
                name: "OrderCancellationRequestItems");

            migrationBuilder.DropTable(
                name: "OrderCancellationRequests");

            migrationBuilder.DropIndex(
                name: "IX_Payments_ReplacementOfRefundId",
                table: "Payments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Payments_Replacement",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "ReplacementOfRefundId",
                table: "Payments");

            migrationBuilder.DropColumn(
                name: "CancelReason",
                table: "OrderDetails");
        }
    }
}
