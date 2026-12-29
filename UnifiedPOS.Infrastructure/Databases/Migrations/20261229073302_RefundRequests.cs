using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class RefundRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AlphaRefundRequest",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StoreId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SaleId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SaleReceiptNumber = table.Column<long>(type: "bigint", nullable: false),
                    RequestedById = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                    Method = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Issue = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    LinesJson = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<string>(type: "nvarchar(8)", maxLength: 8, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    DecidedById = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    DecidedOn = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DecisionNote = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    RefundId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AlphaRefundRequest", x => x.Id);
                    table.CheckConstraint("CK_AlphaRefundRequest_Values", "[Status] IN ('pending','approved','rejected') AND [Method] IN ('cash','card-external') AND [Revision] > 0");
                    table.ForeignKey(
                        name: "FK_AlphaRefundRequest_AlphaRefund_RefundId",
                        column: x => x.RefundId,
                        principalTable: "AlphaRefund",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AlphaRefundRequest_CheckoutDraft_SaleId",
                        column: x => x.SaleId,
                        principalTable: "CheckoutDraft",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AlphaRefundRequest_OrganizationId_Status_CreatedOn",
                table: "AlphaRefundRequest",
                columns: new[] { "OrganizationId", "Status", "CreatedOn" });

            migrationBuilder.CreateIndex(
                name: "IX_AlphaRefundRequest_RefundId",
                table: "AlphaRefundRequest",
                column: "RefundId");

            migrationBuilder.CreateIndex(
                name: "IX_AlphaRefundRequest_SaleId",
                table: "AlphaRefundRequest",
                column: "SaleId",
                unique: true,
                filter: "[Status] = 'pending'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AlphaRefundRequest");
        }
    }
}
