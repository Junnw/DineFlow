using Microsoft.EntityFrameworkCore.Migrations;

namespace DineFlow.Core.Migrations;

public partial class GateTakeawayFulfillmentOnPayment : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DECLARE @total bigint, @paid bigint, @unpaid bigint, @paymentRows bigint;

            -- Hold both tables through the EF migration transaction so the
            -- preflight and reconciliation see the same rows.
            SELECT @total = COUNT_BIG(*) FROM dbo.Orders WITH (TABLOCKX, HOLDLOCK)
            WHERE Mode = N'Takeaway';
            SELECT @paymentRows = COUNT_BIG(*) FROM dbo.Payments WITH (TABLOCKX, HOLDLOCK);

            IF EXISTS (SELECT 1 FROM dbo.Orders WHERE Status NOT IN (N'Received', N'Accepted'))
                THROW 51020, 'Unexpected legacy order status. Review the database before applying fulfillment migration.', 1;

            IF EXISTS (
                SELECT 1 FROM dbo.Payments p
                LEFT JOIN dbo.Orders o ON o.Id = p.OrderId
                WHERE o.Id IS NULL OR o.Mode <> N'Takeaway'
                   OR p.AmountMyr <> o.Total OR p.Currency <> o.Currency
                   OR p.Status NOT IN (1, 2, 3, 4) OR p.Method NOT IN (1, 2, 3)
                   OR (p.Status = 2 AND (p.ConfirmedAtUtc IS NULL
                       OR (p.Method = 1 AND p.ResolvedByStaffAccountId IS NULL)
                       OR (p.Method <> 1 AND p.ResolvedByStaffAccountId IS NOT NULL)))
                   OR (p.Status <> 2 AND (p.ConfirmedAtUtc IS NOT NULL OR p.ResolvedByStaffAccountId IS NOT NULL))
            ) OR EXISTS (
                SELECT 1 FROM dbo.Payments WHERE Status IN (1, 2)
                GROUP BY OrderId HAVING COUNT_BIG(*) > 1
            )
                THROW 51021, 'Inconsistent legacy payment data. Review the affected orders before applying fulfillment migration.', 1;

            SELECT @paid = COUNT_BIG(*) FROM dbo.Orders o
            WHERE o.Mode = N'Takeaway'
              AND EXISTS (SELECT 1 FROM dbo.Payments p WHERE p.OrderId = o.Id AND p.Status = 2);
            SET @unpaid = @total - @paid;
            PRINT CONCAT('Fulfillment preflight: takeaway=', @total, ', paid=', @paid,
                ', unpaid to reconcile=', @unpaid, ', payment rows=', @paymentRows);
            """);

        migrationBuilder.DropCheckConstraint(name: "CK_Orders_Status", table: "Orders");
        migrationBuilder.AddCheckConstraint(
            name: "CK_Orders_Status",
            table: "Orders",
            sql: "[Status] IN (N'AwaitingPayment', N'Received', N'Accepted', N'Ready', N'HandedOff')");

        migrationBuilder.Sql("""
            UPDATE o SET Status = N'AwaitingPayment'
            FROM dbo.Orders o
            WHERE o.Mode = N'Takeaway' AND o.Status IN (N'Received', N'Accepted')
              AND NOT EXISTS (
                  SELECT 1 FROM dbo.Payments p WHERE p.OrderId = o.Id AND p.Status = 2
              );
            PRINT CONCAT('Fulfillment reconciliation: updated=', ROWCOUNT_BIG());
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (
                SELECT 1 FROM dbo.Orders WITH (TABLOCKX, HOLDLOCK)
                WHERE Status NOT IN (N'Received', N'Accepted')
            )
                THROW 51022, 'Rollback would invalidate fulfillment statuses. Use the reviewed database recovery plan.', 1;
            """);

        migrationBuilder.DropCheckConstraint(name: "CK_Orders_Status", table: "Orders");
        migrationBuilder.AddCheckConstraint(
            name: "CK_Orders_Status",
            table: "Orders",
            sql: "[Status] IN (N'Received', N'Accepted')");
    }
}
