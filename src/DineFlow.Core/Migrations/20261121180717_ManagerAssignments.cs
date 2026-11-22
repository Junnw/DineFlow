using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DineFlow.Migrations
{
    /// <inheritdoc />
    public partial class ManagerAssignments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT BranchId FROM StaffBranches WHERE IsActive=1 AND Role='Manager' GROUP BY BranchId HAVING COUNT(*)>1)
                    THROW 51011,'Existing branch has multiple active Managers. Review assignments before migration.',1;
                IF EXISTS (SELECT StaffAccountId FROM StaffBranches WHERE IsActive=1 AND Role='Manager' GROUP BY StaffAccountId HAVING COUNT(*)>1)
                    THROW 51012,'Existing Manager has multiple active branches. Review assignments before migration.',1;
                """);
            migrationBuilder.DropIndex(
                name: "IX_StaffBranches_BranchId",
                table: "StaffBranches");

            migrationBuilder.CreateIndex(
                name: "IX_StaffBranches_BranchId",
                table: "StaffBranches",
                column: "BranchId",
                unique: true,
                filter: "[IsActive] = 1 AND [Role] = N'Manager'");

            migrationBuilder.CreateIndex(
                name: "IX_StaffBranches_StaffAccountId",
                table: "StaffBranches",
                column: "StaffAccountId",
                unique: true,
                filter: "[IsActive] = 1 AND [Role] = N'Manager'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_StaffBranches_BranchId",
                table: "StaffBranches");

            migrationBuilder.DropIndex(
                name: "IX_StaffBranches_StaffAccountId",
                table: "StaffBranches");

            migrationBuilder.CreateIndex(
                name: "IX_StaffBranches_BranchId",
                table: "StaffBranches",
                column: "BranchId");
        }
    }
}
