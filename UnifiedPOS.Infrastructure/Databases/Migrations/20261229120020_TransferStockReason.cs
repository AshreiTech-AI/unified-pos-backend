using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class TransferStockReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_StockMovement_Values",
                table: "StockMovement");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockMovement_Values",
                table: "StockMovement",
                sql: "[QuantityDelta] <> 0 AND [Reason] IN ('received','damaged','count','other','transfer','sale','refund','void') AND (([Reason] = 'sale' AND [DraftId] IS NOT NULL AND [QuantityDelta] < 0) OR ([Reason] IN ('refund','void') AND [DraftId] IS NOT NULL AND [QuantityDelta] > 0) OR ([Reason] NOT IN ('sale','refund','void') AND [DraftId] IS NULL))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_StockMovement_Values",
                table: "StockMovement");

            migrationBuilder.AddCheckConstraint(
                name: "CK_StockMovement_Values",
                table: "StockMovement",
                sql: "[QuantityDelta] <> 0 AND [Reason] IN ('received','damaged','count','other','sale','refund','void') AND (([Reason] = 'sale' AND [DraftId] IS NOT NULL AND [QuantityDelta] < 0) OR ([Reason] IN ('refund','void') AND [DraftId] IS NOT NULL AND [QuantityDelta] > 0) OR ([Reason] NOT IN ('sale','refund','void') AND [DraftId] IS NULL))");
        }
    }
}
