using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class ExchangeLink : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ExchangeRefundId",
                table: "CheckoutDraft",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_CheckoutDraft_ExchangeRefundId",
                table: "CheckoutDraft",
                column: "ExchangeRefundId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_CheckoutDraft_ExchangeRefundId",
                table: "CheckoutDraft");

            migrationBuilder.DropColumn(
                name: "ExchangeRefundId",
                table: "CheckoutDraft");
        }
    }
}
