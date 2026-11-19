using DineFlow.Models;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
namespace DineFlow.Migrations;

[DbContext(typeof(PortalDb)), Migration("20261119000100_TakeawayCheckout")]
public class TakeawayCheckout : Migration
{
    protected override void Up(MigrationBuilder migration)
    {
        migration.AddColumn<string>("bID","Branches",type:"nvarchar(8)",nullable:true);
        migration.Sql("""
            DECLARE @locations TABLE(code nvarchar(8), name nvarchar(100));
            INSERT @locations VALUES ('bID1','Bukit Bintang'),('bID2','Subang Jaya'),('bID3','Petaling Jaya'),('bID4','Damansara Heights'),('bID5','Setapak');
            UPDATE b SET bID=l.code FROM Branches b JOIN @locations l ON LOWER(REPLACE(b.Name,' ',''))=LOWER(REPLACE(l.name,' ',''));
            IF EXISTS(SELECT 1 FROM Branches WHERE bID IS NULL) OR EXISTS(SELECT bID FROM Branches GROUP BY bID HAVING COUNT(*)>1)
              THROW 50001,'Unmatched or duplicate existing branch. Review branch identities before migration.',1;
            INSERT Branches(Name,IsActive,bID) SELECT name,1,code FROM @locations l WHERE NOT EXISTS(SELECT 1 FROM Branches WHERE bID=l.code);
            ALTER TABLE Branches ALTER COLUMN bID nvarchar(8) NOT NULL;
            CREATE UNIQUE INDEX IX_Branches_BID ON Branches(bID);
            CREATE TABLE checkoutattempt_dup (
              Id uniqueidentifier PRIMARY KEY, BranchId int NOT NULL REFERENCES Branches(Id), GuestHash nvarchar(64) NOT NULL,
              Revision uniqueidentifier NOT NULL, RequestHash nvarchar(64) NOT NULL, RecoveryHash nvarchar(64) NOT NULL,
              CatalogVersion nvarchar(32) NOT NULL, CreatedAtUtc datetimeoffset NOT NULL, GuestExpiresAtUtc datetimeoffset NOT NULL, State int NOT NULL);
            CREATE INDEX IX_checkoutattempt_dup_BranchId ON checkoutattempt_dup(BranchId);
            CREATE UNIQUE INDEX IX_checkoutattempt_dup_GuestHash_Revision ON checkoutattempt_dup(GuestHash,Revision);
            CREATE UNIQUE INDEX IX_checkoutattempt_dup_RecoveryHash ON checkoutattempt_dup(RecoveryHash);
            CREATE TABLE Orders (Id bigint IDENTITY PRIMARY KEY, AttemptId uniqueidentifier NOT NULL REFERENCES checkoutattempt_dup(Id),
              CreatedAtUtc datetimeoffset NOT NULL, Mode nvarchar(12) NOT NULL, Currency nvarchar(3) NOT NULL, Total decimal(18,2) NOT NULL);
            CREATE UNIQUE INDEX IX_Orders_AttemptId ON Orders(AttemptId);
            CREATE TABLE OrderLines(OrderId bigint NOT NULL REFERENCES Orders(Id) ON DELETE CASCADE, ProductId nvarchar(32) NOT NULL,
              Name nvarchar(200) NOT NULL, Portion nvarchar(120) NOT NULL, UnitPrice decimal(18,2) NOT NULL, Quantity int NOT NULL,
              PRIMARY KEY(OrderId,ProductId), CONSTRAINT CK_OrderLines_Quantity CHECK(Quantity BETWEEN 1 AND 2));
            """);
    }
    protected override void Down(MigrationBuilder migration) =>
        throw new NotSupportedException("Restore a reviewed database backup to roll back checkout and its order history.");
}
