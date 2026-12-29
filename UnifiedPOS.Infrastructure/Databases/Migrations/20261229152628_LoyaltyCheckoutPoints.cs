using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class LoyaltyCheckoutPoints : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CheckoutDraftDiscount_Values",
                table: "CheckoutDraftDiscount");

            migrationBuilder.AddColumn<int>(
                name: "PointsEarned",
                table: "CheckoutDraft",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "PointsRedeemed",
                table: "CheckoutDraft",
                type: "int",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddCheckConstraint(
                name: "CK_CheckoutDraftDiscount_Values",
                table: "CheckoutDraftDiscount",
                sql: "[AmountCents] > 0 AND [Source] IN ('automatic','coupon','manual','cashier','points')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_CheckoutDraftDiscount_Values",
                table: "CheckoutDraftDiscount");

            migrationBuilder.DropColumn(
                name: "PointsEarned",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "PointsRedeemed",
                table: "CheckoutDraft");

            migrationBuilder.AddCheckConstraint(
                name: "CK_CheckoutDraftDiscount_Values",
                table: "CheckoutDraftDiscount",
                sql: "[AmountCents] > 0 AND [Source] IN ('automatic','coupon','manual','cashier')");
        }
    }
}
