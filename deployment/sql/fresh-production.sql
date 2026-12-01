SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF EXISTS (SELECT 1 FROM sys.tables WHERE is_ms_shipped = 0)
    THROW 51010, 'Fresh installation requires an empty database.', 1;
GO
IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

CREATE TABLE [AccessAudits] (
    [Id] bigint NOT NULL IDENTITY,
    [ActorId] int NULL,
    [Description] nvarchar(500) NOT NULL,
    [At] datetimeoffset NOT NULL,
    CONSTRAINT [PK_AccessAudits] PRIMARY KEY ([Id])
);
GO

CREATE TABLE [Branches] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(100) NOT NULL,
    [IsActive] bit NOT NULL,
    CONSTRAINT [PK_Branches] PRIMARY KEY ([Id])
);
GO

CREATE TABLE [StaffAccounts] (
    [Id] int NOT NULL IDENTITY,
    [Email] nvarchar(254) NOT NULL,
    [PasswordHash] nvarchar(500) NOT NULL,
    [IsActive] bit NOT NULL,
    [SecurityVersion] uniqueidentifier NOT NULL,
    CONSTRAINT [PK_StaffAccounts] PRIMARY KEY ([Id])
);
GO

CREATE TABLE [Invitations] (
    [Id] int NOT NULL IDENTITY,
    [Email] nvarchar(254) NOT NULL,
    [TokenHash] nvarchar(64) NOT NULL,
    [Role] nvarchar(20) NOT NULL,
    [BranchId] int NOT NULL,
    [IssuerId] int NOT NULL,
    [ExpiresAt] datetimeoffset NOT NULL,
    [ConsumedAt] datetimeoffset NULL,
    [RevokedAt] datetimeoffset NULL,
    CONSTRAINT [PK_Invitations] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Invitations_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [Branches] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_Invitations_StaffAccounts_IssuerId] FOREIGN KEY ([IssuerId]) REFERENCES [StaffAccounts] ([Id]) ON DELETE CASCADE
);
GO

CREATE TABLE [Ownerships] (
    [Id] int NOT NULL,
    [OwnerStaffAccountId] int NOT NULL,
    CONSTRAINT [PK_Ownerships] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Ownerships_StaffAccounts_OwnerStaffAccountId] FOREIGN KEY ([OwnerStaffAccountId]) REFERENCES [StaffAccounts] ([Id]) ON DELETE CASCADE
);
GO

CREATE TABLE [StaffBranches] (
    [StaffAccountId] int NOT NULL,
    [BranchId] int NOT NULL,
    [Role] nvarchar(20) NOT NULL,
    [IsActive] bit NOT NULL,
    CONSTRAINT [PK_StaffBranches] PRIMARY KEY ([StaffAccountId], [BranchId]),
    CONSTRAINT [FK_StaffBranches_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [Branches] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_StaffBranches_StaffAccounts_StaffAccountId] FOREIGN KEY ([StaffAccountId]) REFERENCES [StaffAccounts] ([Id]) ON DELETE CASCADE
);
GO

CREATE INDEX [IX_Invitations_BranchId] ON [Invitations] ([BranchId]);
GO

CREATE INDEX [IX_Invitations_IssuerId] ON [Invitations] ([IssuerId]);
GO

CREATE UNIQUE INDEX [IX_Invitations_TokenHash] ON [Invitations] ([TokenHash]);
GO

CREATE INDEX [IX_Ownerships_OwnerStaffAccountId] ON [Ownerships] ([OwnerStaffAccountId]);
GO

CREATE UNIQUE INDEX [IX_StaffAccounts_Email] ON [StaffAccounts] ([Email]);
GO

CREATE INDEX [IX_StaffBranches_BranchId] ON [StaffBranches] ([BranchId]);
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261109172849_InitialStaffPortal', N'10.0.14');
GO

CREATE TABLE [OwnershipTransfers] (
    [Id] int NOT NULL IDENTITY,
    [PreviousOwnerId] int NOT NULL,
    [TargetId] int NOT NULL,
    [TokenHash] nvarchar(64) NOT NULL,
    [ExpiresAt] datetimeoffset NOT NULL,
    [ConsumedAt] datetimeoffset NULL,
    CONSTRAINT [PK_OwnershipTransfers] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_OwnershipTransfers_StaffAccounts_TargetId] FOREIGN KEY ([TargetId]) REFERENCES [StaffAccounts] ([Id]) ON DELETE CASCADE
);
GO

CREATE INDEX [IX_OwnershipTransfers_TargetId] ON [OwnershipTransfers] ([TargetId]);
GO

CREATE UNIQUE INDEX [IX_OwnershipTransfers_TokenHash] ON [OwnershipTransfers] ([TokenHash]);
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261109173240_OwnershipTransfer', N'10.0.14');
GO

ALTER TABLE [Branches] ADD [bID] nvarchar(8) NULL;
GO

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
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261119000100_TakeawayCheckout', N'10.0.14');
GO

CREATE TABLE [Products] (
    [Id] nvarchar(32) NOT NULL,
    [CategoryCode] nvarchar(40) NOT NULL,
    [NameEn] nvarchar(200) NOT NULL,
    [NameMs] nvarchar(200) NOT NULL,
    [NameZhHans] nvarchar(200) NOT NULL,
    [DescriptionEn] nvarchar(1000) NOT NULL,
    [DescriptionMs] nvarchar(1000) NOT NULL,
    [DescriptionZhHans] nvarchar(1000) NOT NULL,
    [Portion] nvarchar(120) NOT NULL,
    [UnitsPerPack] int NOT NULL,
    [PriceMyr] decimal(18,2) NOT NULL,
    [Revision] rowversion NOT NULL,
    CONSTRAINT [PK_Products] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_Product_Price] CHECK ([PriceMyr] > 0),
    CONSTRAINT [CK_Product_Units] CHECK ([UnitsPerPack] >= 1)
);
GO

CREATE TABLE [BranchHiddenProducts] (
    [BranchId] int NOT NULL,
    [ProductId] nvarchar(32) NOT NULL,
    CONSTRAINT [PK_BranchHiddenProducts] PRIMARY KEY ([BranchId], [ProductId]),
    CONSTRAINT [FK_BranchHiddenProducts_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [Branches] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_BranchHiddenProducts_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE CASCADE
);
GO

CREATE INDEX [IX_OrderLines_ProductId] ON [OrderLines] ([ProductId]);
GO

CREATE INDEX [IX_BranchHiddenProducts_ProductId] ON [BranchHiddenProducts] ([ProductId]);
GO

DECLARE @missing nvarchar(max);
SELECT @missing = STRING_AGG(CONVERT(nvarchar(max), x.ProductId), ', ')
FROM (SELECT DISTINCT l.ProductId FROM OrderLines l
      WHERE NOT EXISTS (SELECT 1 FROM Products p WHERE p.Id=l.ProductId COLLATE Latin1_General_100_BIN2)) x;
IF @missing IS NOT NULL
BEGIN
    DECLARE @message nvarchar(2048) = CONCAT('Unmapped historical ProductId(s): ', @missing);
    THROW 51001, @message, 1;
END
GO

ALTER TABLE [OrderLines] ADD CONSTRAINT [FK_OrderLines_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([Id]) ON DELETE NO ACTION;
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261121174622_OwnerCatalog', N'10.0.14');
GO

IF EXISTS (SELECT BranchId FROM StaffBranches WHERE IsActive=1 AND Role='Manager' GROUP BY BranchId HAVING COUNT(*)>1)
    THROW 51011,'Existing branch has multiple active Managers. Review assignments before migration.',1;
IF EXISTS (SELECT StaffAccountId FROM StaffBranches WHERE IsActive=1 AND Role='Manager' GROUP BY StaffAccountId HAVING COUNT(*)>1)
    THROW 51012,'Existing Manager has multiple active branches. Review assignments before migration.',1;
GO

DROP INDEX [IX_StaffBranches_BranchId] ON [StaffBranches];
GO

CREATE UNIQUE INDEX [IX_StaffBranches_BranchId] ON [StaffBranches] ([BranchId]) WHERE [IsActive] = 1 AND [Role] = N'Manager';
GO

CREATE UNIQUE INDEX [IX_StaffBranches_StaffAccountId] ON [StaffBranches] ([StaffAccountId]) WHERE [IsActive] = 1 AND [Role] = N'Manager';
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261121180717_ManagerAssignments', N'10.0.14');
GO

CREATE TABLE [Shifts] (
    [Id] int NOT NULL IDENTITY,
    [BranchId] int NOT NULL,
    [EmployeeId] int NOT NULL,
    [Start] datetimeoffset NOT NULL,
    [End] datetimeoffset NOT NULL,
    [Cancelled] bit NOT NULL,
    CONSTRAINT [PK_Shifts] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_Shift_End] CHECK ([End] > [Start]),
    CONSTRAINT [FK_Shifts_Branches_BranchId] FOREIGN KEY ([BranchId]) REFERENCES [Branches] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_Shifts_StaffAccounts_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [StaffAccounts] ([Id]) ON DELETE NO ACTION
);
GO

CREATE INDEX [IX_Shifts_BranchId] ON [Shifts] ([BranchId]);
GO

CREATE INDEX [IX_Shifts_EmployeeId_Start] ON [Shifts] ([EmployeeId], [Start]);
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261121191516_WeeklySchedule', N'10.0.14');
GO

CREATE TABLE [Attendances] (
    [ShiftId] int NOT NULL,
    [CheckedIn] datetimeoffset NOT NULL,
    [CheckedOut] datetimeoffset NULL,
    CONSTRAINT [PK_Attendances] PRIMARY KEY ([ShiftId]),
    CONSTRAINT [CK_Attendance_Order] CHECK ([CheckedOut] IS NULL OR [CheckedOut] >= [CheckedIn]),
    CONSTRAINT [FK_Attendances_Shifts_ShiftId] FOREIGN KEY ([ShiftId]) REFERENCES [Shifts] ([Id]) ON DELETE NO ACTION
);
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261122041116_ShiftAttendance', N'10.0.14');
GO

ALTER TABLE [Orders] ADD [Status] nvarchar(16) NOT NULL DEFAULT N'Received';
GO

ALTER TABLE [Orders] ADD CONSTRAINT [CK_Orders_Status] CHECK ([Status] IN (N'Received', N'Accepted'));
GO

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261123000100_OrderAcknowledgement', N'10.0.14');
GO


COMMIT;
GO
