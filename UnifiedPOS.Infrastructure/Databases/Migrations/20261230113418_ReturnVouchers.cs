using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class ReturnVouchers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "NotExchangeable",
                table: "Product",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "NotRefundable",
                table: "Product",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<int>(
                name: "ExchangeWindowDays",
                table: "Organization",
                type: "int",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.AddColumn<int>(
                name: "RefundWindowDays",
                table: "Organization",
                type: "int",
                nullable: false,
                defaultValue: 10);

            migrationBuilder.AddColumn<int>(
                name: "VoucherValidDays",
                table: "Organization",
                type: "int",
                nullable: false,
                defaultValue: 7);

            migrationBuilder.AddColumn<bool>(
                name: "NotExchangeable",
                table: "CheckoutDraftLine",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "NotRefundable",
                table: "CheckoutDraftLine",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "AlphaReturnVoucher",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SaleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SaleReceiptNumber = table.Column<long>(type: "bigint", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    AmountCents = table.Column<long>(type: "bigint", nullable: false),
                    LinesJson = table.Column<string>(type: "nvarchar(max)", maxLength: -1, nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    IsException = table.Column<bool>(type: "bit", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(9)", maxLength: 9, nullable: false),
                    ExpiresOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    IssuedById = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    RedeemedById = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    RedeemedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RefundId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlphaReturnVoucher", x => x.Id);
                    table.CheckConstraint("CK_AlphaReturnVoucher_Values", "[Kind] IN ('refund','exchange') AND [Status] IN ('open','redeemed','cancelled','expired') AND [AmountCents] >= 0 AND [Revision] > 0");
                    table.ForeignKey(
                        name: "FK_AlphaReturnVoucher_AlphaRefund_RefundId",
                        column: x => x.RefundId,
                        principalTable: "AlphaRefund",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AlphaReturnVoucher_CheckoutDraft_SaleId",
                        column: x => x.SaleId,
                        principalTable: "CheckoutDraft",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AlphaReturnVoucher_OrganizationId_Code",
                table: "AlphaReturnVoucher",
                columns: new[] { "OrganizationId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AlphaReturnVoucher_OrganizationId_CreatedOn",
                table: "AlphaReturnVoucher",
                columns: new[] { "OrganizationId", "CreatedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_AlphaReturnVoucher_RefundId",
                table: "AlphaReturnVoucher",
                column: "RefundId");

            migrationBuilder.CreateIndex(
                name: "IX_AlphaReturnVoucher_SaleId",
                table: "AlphaReturnVoucher",
                column: "SaleId",
                unique: true,
                filter: "[Status] = 'open'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AlphaReturnVoucher");

            migrationBuilder.DropColumn(
                name: "NotExchangeable",
                table: "Product");

            migrationBuilder.DropColumn(
                name: "NotRefundable",
                table: "Product");

            migrationBuilder.DropColumn(
                name: "ExchangeWindowDays",
                table: "Organization");

            migrationBuilder.DropColumn(
                name: "RefundWindowDays",
                table: "Organization");

            migrationBuilder.DropColumn(
                name: "VoucherValidDays",
                table: "Organization");

            migrationBuilder.DropColumn(
                name: "NotExchangeable",
                table: "CheckoutDraftLine");

            migrationBuilder.DropColumn(
                name: "NotRefundable",
                table: "CheckoutDraftLine");
        }
    }
}
