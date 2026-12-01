BEGIN TRANSACTION;
CREATE TABLE [Payments] (
    [Id] bigint NOT NULL IDENTITY,
    [OrderId] bigint NOT NULL,
    [RequestKey] uniqueidentifier NOT NULL,
    [Method] int NOT NULL,
    [Status] int NOT NULL,
    [AmountMyr] decimal(18,2) NOT NULL,
    [Currency] nvarchar(3) NOT NULL,
    [Reference] nvarchar(36) NOT NULL,
    [CreatedAtUtc] datetimeoffset NOT NULL,
    [ConfirmedAtUtc] datetimeoffset NULL,
    [ResolvedByStaffAccountId] int NULL,
    CONSTRAINT [PK_Payments] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_Payments_Amount] CHECK ([AmountMyr] > 0 AND [Currency] = N'MYR'),
    CONSTRAINT [CK_Payments_Confirmation] CHECK (([Status] = 2 AND [ConfirmedAtUtc] IS NOT NULL AND (([Method] = 1 AND [ResolvedByStaffAccountId] IS NOT NULL) OR ([Method] <> 1 AND [ResolvedByStaffAccountId] IS NULL))) OR ([Status] <> 2 AND [ConfirmedAtUtc] IS NULL AND [ResolvedByStaffAccountId] IS NULL)),
    CONSTRAINT [CK_Payments_Method] CHECK ([Method] IN (1, 2, 3)),
    CONSTRAINT [CK_Payments_Status] CHECK ([Status] IN (1, 2, 3, 4)),
    CONSTRAINT [FK_Payments_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_Payments_StaffAccounts_ResolvedByStaffAccountId] FOREIGN KEY ([ResolvedByStaffAccountId]) REFERENCES [StaffAccounts] ([Id]) ON DELETE NO ACTION
);

CREATE UNIQUE INDEX [IX_Payments_Reference] ON [Payments] ([Reference]);

CREATE UNIQUE INDEX [IX_Payments_RequestKey] ON [Payments] ([RequestKey]);

CREATE INDEX [IX_Payments_ResolvedByStaffAccountId] ON [Payments] ([ResolvedByStaffAccountId]);

CREATE UNIQUE INDEX [UX_Payments_ConfirmedOrder] ON [Payments] ([OrderId]) WHERE [Status] = 2;

CREATE UNIQUE INDEX [UX_Payments_PendingOrder] ON [Payments] ([OrderId]) WHERE [Status] = 1;

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261201182237_AddOrderPayments', N'10.0.14');

COMMIT;
GO
