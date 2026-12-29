using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class LoyaltyRefundPoints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AlphaRefund_Values",
                table: "AlphaRefund");

            migrationBuilder.AddColumn<int>(
                name: "PointsRestored",
                table: "AlphaRefund",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PointsReversed",
                table: "AlphaRefund",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "CK_AlphaRefund_Values",
                table: "AlphaRefund",
                sql: "[Kind] IN ('refund','void') AND [Method] IN ('cash','card-external') AND [AmountCents] >= 0 AND [TaxCents] BETWEEN 0 AND [AmountCents] AND [ReceiptNumber] > 0");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_AlphaRefund_Values",
                table: "AlphaRefund");

            migrationBuilder.DropColumn(
                name: "PointsRestored",
                table: "AlphaRefund");

            migrationBuilder.DropColumn(
                name: "PointsReversed",
                table: "AlphaRefund");

            migrationBuilder.AddCheckConstraint(
                name: "CK_AlphaRefund_Values",
                table: "AlphaRefund",
                sql: "[Kind] IN ('refund','void') AND [Method] IN ('cash','card-external') AND [AmountCents] > 0 AND [TaxCents] BETWEEN 0 AND [AmountCents] AND [ReceiptNumber] > 0");
        }
    }
}
