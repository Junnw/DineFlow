using Microsoft.EntityFrameworkCore.Migrations;
#nullable disable
namespace DineFlow.Migrations;

public partial class OrderAcknowledgement : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "Status", table: "Orders", type: "nvarchar(16)", maxLength: 16, nullable: false, defaultValue: "Received");
        migrationBuilder.AddCheckConstraint(name: "CK_Orders_Status", table: "Orders", sql: "[Status] IN (N'Received', N'Accepted')");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(name: "CK_Orders_Status", table: "Orders");
        migrationBuilder.DropColumn(name: "Status", table: "Orders");
    }
}
