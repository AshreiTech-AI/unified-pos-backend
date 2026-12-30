using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class AuditFixes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_StoreDayCloseTotal_Values",
                table: "StoreDayCloseTotal");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockMovement_Values",
                table: "StockMovement");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CheckoutTender_Values",
                table: "CheckoutTender");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AlphaRefund_Values",
                table: "AlphaRefund");

            migrationBuilder.AddColumn<long>(
                name: "CashRefundCents",
                table: "StoreDayCloseTotal",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddColumn<long>(
                name: "RefundCents",
                table: "StoreDayCloseTotal",
                type: "bigint",
                nullable: false,
                defaultValue: 0L);

            migrationBuilder.AddCheckConstraint(
                name: "CK_StoreDayCloseTotal_Values",
                table: "StoreDayCloseTotal",
                sql: "[SalesCount] >= 0 AND [TotalCents] >= 0 AND [TaxCents] >= 0 AND [CashCents] >= 0 AND [CardCents] >= 0 AND [RefundCents] >= 0 AND [CashRefundCents] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockMovement_Values",
                table: "StockMovement",
                sql: "[QuantityDelta] <> 0 AND [Reason] IN ('received','damaged','count','other','transfer','return','sale','refund','void') AND (([Reason] = 'sale' AND [DraftId] IS NOT NULL AND [QuantityDelta] < 0) OR ([Reason] IN ('refund','void') AND [DraftId] IS NOT NULL AND [QuantityDelta] > 0) OR ([Reason] NOT IN ('sale','refund','void') AND [DraftId] IS NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CheckoutTender_Values",
                table: "CheckoutTender",
                sql: "[Method] IN ('cash','card-external','exchange-credit') AND [Sequence] BETWEEN 0 AND 9 AND [AmountCents] BETWEEN 1 AND 10000000000 AND [ChangeCents] >= 0 AND (([Method] = 'cash' AND [CashReceivedCents] = [AmountCents] + [ChangeCents]) OR ([Method] <> 'cash' AND [CashReceivedCents] IS NULL AND [ChangeCents] = 0))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AlphaRefund_Values",
                table: "AlphaRefund",
                sql: "[Kind] IN ('refund','void') AND [Method] IN ('cash','card-external','exchange-credit') AND [AmountCents] >= 0 AND [TaxCents] BETWEEN 0 AND [AmountCents] AND [ReceiptNumber] > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_StoreDayCloseTotal_Values",
                table: "StoreDayCloseTotal");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StockMovement_Values",
                table: "StockMovement");

            migrationBuilder.DropCheckConstraint(
                name: "CK_CheckoutTender_Values",
                table: "CheckoutTender");

            migrationBuilder.DropCheckConstraint(
                name: "CK_AlphaRefund_Values",
                table: "AlphaRefund");

            migrationBuilder.DropColumn(
                name: "CashRefundCents",
                table: "StoreDayCloseTotal");

            migrationBuilder.DropColumn(
                name: "RefundCents",
                table: "StoreDayCloseTotal");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StoreDayCloseTotal_Values",
                table: "StoreDayCloseTotal",
                sql: "[SalesCount] >= 0 AND [TotalCents] >= 0 AND [TaxCents] >= 0 AND [CashCents] >= 0 AND [CardCents] >= 0");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockMovement_Values",
                table: "StockMovement",
                sql: "[QuantityDelta] <> 0 AND [Reason] IN ('received','damaged','count','other','transfer','sale','refund','void') AND (([Reason] = 'sale' AND [DraftId] IS NOT NULL AND [QuantityDelta] < 0) OR ([Reason] IN ('refund','void') AND [DraftId] IS NOT NULL AND [QuantityDelta] > 0) OR ([Reason] NOT IN ('sale','refund','void') AND [DraftId] IS NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CheckoutTender_Values",
                table: "CheckoutTender",
                sql: "[Method] IN ('cash','card-external') AND [Sequence] BETWEEN 0 AND 9 AND [AmountCents] BETWEEN 1 AND 10000000000 AND [ChangeCents] >= 0 AND (([Method] = 'cash' AND [CashReceivedCents] = [AmountCents] + [ChangeCents]) OR ([Method] = 'card-external' AND [CashReceivedCents] IS NULL AND [ChangeCents] = 0))");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AlphaRefund_Values",
                table: "AlphaRefund",
                sql: "[Kind] IN ('refund','void') AND [Method] IN ('cash','card-external') AND [AmountCents] >= 0 AND [TaxCents] BETWEEN 0 AND [AmountCents] AND [ReceiptNumber] > 0");
        }
    }
}
