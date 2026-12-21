using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UnifiedPOS.Infrastructure.Databases.Migrations
{
    /// <inheritdoc />
    public partial class DiscountTemplatesAndAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DiscountConfigurationVersion_DiscountConfiguration_DiscountId_OrganizationId",
                table: "DiscountConfigurationVersion");

            migrationBuilder.DropForeignKey(
                name: "FK_DiscountReference_DiscountConfiguration_DiscountId_OrganizationId",
                table: "DiscountReference");

            migrationBuilder.DropIndex(
                name: "IX_DiscountReference_DiscountId_OrganizationId",
                table: "DiscountReference");

            migrationBuilder.DropIndex(
                name: "IX_DiscountConfigurationVersion_DiscountId_OrganizationId",
                table: "DiscountConfigurationVersion");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_DiscountConfiguration_Id_OrganizationId",
                table: "DiscountConfiguration");

            // SQL Server will not alter the nullability of an indexed column; both indexes are rebuilt identically below.
            migrationBuilder.DropIndex(
                name: "IX_DiscountConfiguration_OrganizationId_Coupon",
                table: "DiscountConfiguration");

            migrationBuilder.DropIndex(
                name: "IX_DiscountConfiguration_OrganizationId_Name_Id",
                table: "DiscountConfiguration");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DiscountConfiguration_State",
                table: "DiscountConfiguration");

            migrationBuilder.AlterColumn<Guid>(
                name: "OrganizationId",
                table: "DiscountConfigurationVersion",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AlterColumn<Guid>(
                name: "OrganizationId",
                table: "DiscountConfiguration",
                type: "uniqueidentifier",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier");

            migrationBuilder.AddColumn<Guid>(
                name: "CreatedBy",
                table: "DiscountConfiguration",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "DiscountOrganizationAssignment",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    DiscountId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrganizationId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    State = table.Column<string>(type: "nvarchar(16)", maxLength: 16, nullable: false),
                    Revision = table.Column<long>(type: "bigint", nullable: false),
                    CreatedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ModifiedOn = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Version = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DiscountOrganizationAssignment", x => x.Id);
                    table.CheckConstraint("CK_DiscountOrganizationAssignment_State", "[Revision] > 0 AND [State] IN ('inactive','active')");
                    table.ForeignKey(
                        name: "FK_DiscountOrganizationAssignment_DiscountConfiguration_DiscountId",
                        column: x => x.DiscountId,
                        principalTable: "DiscountConfiguration",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_DiscountOrganizationAssignment_Organization_OrganizationId",
                        column: x => x.OrganizationId,
                        principalTable: "Organization",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            // Every existing organization discount becomes a template owned by, and assigned to, its organization. Configurations are
            // not copied or removed: the former organization lifecycle splits into template state plus the organization's assignment state
            // (active -> configured + active, paused -> configured + inactive; draft/configured/archived are kept with an inactive assignment).
            migrationBuilder.Sql(@"
INSERT INTO [DiscountOrganizationAssignment] ([Id], [DiscountId], [OrganizationId], [State], [Revision], [CreatedOn], [ModifiedOn])
SELECT NEWID(), d.[Id], d.[OrganizationId], CASE WHEN d.[State] = 'active' THEN 'active' ELSE 'inactive' END, CAST(1 AS bigint), d.[CreatedOn], d.[ModifiedOn]
FROM [DiscountConfiguration] d
WHERE d.[OrganizationId] IS NOT NULL;");

            migrationBuilder.Sql("UPDATE [DiscountConfiguration] SET [State] = 'configured' WHERE [State] IN ('active', 'paused');");

            migrationBuilder.AddCheckConstraint(
                name: "CK_DiscountConfiguration_State",
                table: "DiscountConfiguration",
                sql: "[Revision] > 0 AND [State] IN ('draft','configured','archived') AND ISJSON([ConfigurationJson]) = 1");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountConfiguration_OrganizationId_Coupon",
                table: "DiscountConfiguration",
                columns: new[] { "OrganizationId", "Coupon" },
                unique: true,
                filter: "[Coupon] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountConfiguration_OrganizationId_Name_Id",
                table: "DiscountConfiguration",
                columns: new[] { "OrganizationId", "Name", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountOrganizationAssignment_DiscountId_OrganizationId",
                table: "DiscountOrganizationAssignment",
                columns: new[] { "DiscountId", "OrganizationId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DiscountOrganizationAssignment_OrganizationId_State_DiscountId",
                table: "DiscountOrganizationAssignment",
                columns: new[] { "OrganizationId", "State", "DiscountId" });

            migrationBuilder.AddForeignKey(
                name: "FK_DiscountConfigurationVersion_DiscountConfiguration_DiscountId",
                table: "DiscountConfigurationVersion",
                column: "DiscountId",
                principalTable: "DiscountConfiguration",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DiscountReference_DiscountConfiguration_DiscountId",
                table: "DiscountReference",
                column: "DiscountId",
                principalTable: "DiscountConfiguration",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DiscountConfigurationVersion_DiscountConfiguration_DiscountId",
                table: "DiscountConfigurationVersion");

            migrationBuilder.DropForeignKey(
                name: "FK_DiscountReference_DiscountConfiguration_DiscountId",
                table: "DiscountReference");

            // Platform templates have no owning organization, which the previous schema cannot represent. Refuse rather than lose them.
            migrationBuilder.Sql(@"
IF EXISTS (SELECT 1 FROM [DiscountConfiguration] WHERE [OrganizationId] IS NULL)
    THROW 50001, 'Cannot roll back: platform discount templates exist. Archive and export them first.', 1;");

            migrationBuilder.DropCheckConstraint(
                name: "CK_DiscountConfiguration_State",
                table: "DiscountConfiguration");

            migrationBuilder.Sql(@"
UPDATE d SET d.[State] = 'active'
FROM [DiscountConfiguration] d
INNER JOIN [DiscountOrganizationAssignment] a ON a.[DiscountId] = d.[Id] AND a.[OrganizationId] = d.[OrganizationId]
WHERE d.[State] = 'configured' AND a.[State] = 'active';");

            migrationBuilder.DropTable(
                name: "DiscountOrganizationAssignment");

            migrationBuilder.DropColumn(
                name: "CreatedBy",
                table: "DiscountConfiguration");

            migrationBuilder.DropIndex(
                name: "IX_DiscountConfiguration_OrganizationId_Coupon",
                table: "DiscountConfiguration");

            migrationBuilder.DropIndex(
                name: "IX_DiscountConfiguration_OrganizationId_Name_Id",
                table: "DiscountConfiguration");

            migrationBuilder.AlterColumn<Guid>(
                name: "OrganizationId",
                table: "DiscountConfigurationVersion",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "OrganizationId",
                table: "DiscountConfiguration",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uniqueidentifier",
                oldNullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_DiscountConfiguration_Id_OrganizationId",
                table: "DiscountConfiguration",
                columns: new[] { "Id", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountConfiguration_OrganizationId_Coupon",
                table: "DiscountConfiguration",
                columns: new[] { "OrganizationId", "Coupon" },
                unique: true,
                filter: "[Coupon] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DiscountConfiguration_OrganizationId_Name_Id",
                table: "DiscountConfiguration",
                columns: new[] { "OrganizationId", "Name", "Id" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountReference_DiscountId_OrganizationId",
                table: "DiscountReference",
                columns: new[] { "DiscountId", "OrganizationId" });

            migrationBuilder.CreateIndex(
                name: "IX_DiscountConfigurationVersion_DiscountId_OrganizationId",
                table: "DiscountConfigurationVersion",
                columns: new[] { "DiscountId", "OrganizationId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_DiscountConfiguration_State",
                table: "DiscountConfiguration",
                sql: "[Revision] > 0 AND [State] IN ('draft','configured','active','paused','archived') AND ISJSON([ConfigurationJson]) = 1");

            migrationBuilder.AddForeignKey(
                name: "FK_DiscountConfigurationVersion_DiscountConfiguration_DiscountId_OrganizationId",
                table: "DiscountConfigurationVersion",
                columns: new[] { "DiscountId", "OrganizationId" },
                principalTable: "DiscountConfiguration",
                principalColumns: new[] { "Id", "OrganizationId" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DiscountReference_DiscountConfiguration_DiscountId_OrganizationId",
                table: "DiscountReference",
                columns: new[] { "DiscountId", "OrganizationId" },
                principalTable: "DiscountConfiguration",
                principalColumns: new[] { "Id", "OrganizationId" },
                onDelete: ReferentialAction.Restrict);
        }
    }
}
