IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Categories] (
        [CategoryId] int NOT NULL IDENTITY,
        [CategoryName] nvarchar(150) NOT NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_Categories] PRIMARY KEY ([CategoryId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [ComputerRooms] (
        [RoomId] int NOT NULL IDENTITY,
        [RoomName] nvarchar(100) NOT NULL,
        [Floor] int NOT NULL,
        [Description] nvarchar(255) NULL,
        CONSTRAINT [PK_ComputerRooms] PRIMARY KEY ([RoomId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [ComputerTypes] (
        [ComputerTypeId] int NOT NULL IDENTITY,
        [TypeName] nvarchar(100) NOT NULL,
        [CPU] nvarchar(100) NULL,
        [RAM] nvarchar(50) NULL,
        [GPU] nvarchar(100) NULL,
        [PricePerHour] decimal(12,2) NOT NULL,
        [Description] nvarchar(255) NULL,
        CONSTRAINT [PK_ComputerTypes] PRIMARY KEY ([ComputerTypeId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Customers] (
        [CustomerId] int NOT NULL IDENTITY,
        [FullName] nvarchar(150) NOT NULL,
        [Phone] nvarchar(20) NOT NULL,
        [Email] nvarchar(150) NULL,
        [WalletBalance] decimal(12,2) NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Customers] PRIMARY KEY ([CustomerId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Games] (
        [GameId] int NOT NULL IDENTITY,
        [GameName] nvarchar(100) NOT NULL,
        [TeamSize] int NOT NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_Games] PRIMARY KEY ([GameId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Permissions] (
        [PermissionId] int NOT NULL IDENTITY,
        [PermissionName] nvarchar(100) NOT NULL,
        [Description] nvarchar(255) NULL,
        CONSTRAINT [PK_Permissions] PRIMARY KEY ([PermissionId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Promotions] (
        [PromotionId] int NOT NULL IDENTITY,
        [PromoName] nvarchar(150) NOT NULL,
        [DiscountType] nvarchar(50) NOT NULL,
        [DiscountValue] decimal(12,2) NOT NULL,
        [StartDate] datetime2 NOT NULL,
        [EndDate] datetime2 NOT NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_Promotions] PRIMARY KEY ([PromotionId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Roles] (
        [RoleId] int NOT NULL IDENTITY,
        [RoleName] nvarchar(100) NOT NULL,
        [Description] nvarchar(255) NULL,
        CONSTRAINT [PK_Roles] PRIMARY KEY ([RoleId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Suppliers] (
        [SupplierId] int NOT NULL IDENTITY,
        [SupplierName] nvarchar(150) NOT NULL,
        [Phone] nvarchar(20) NULL,
        [Email] nvarchar(150) NULL,
        [Address] nvarchar(255) NULL,
        CONSTRAINT [PK_Suppliers] PRIMARY KEY ([SupplierId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Products] (
        [ProductId] int NOT NULL IDENTITY,
        [CategoryId] int NOT NULL,
        [ProductName] nvarchar(150) NOT NULL,
        [Price] decimal(12,2) NOT NULL,
        [Stock] int NOT NULL,
        [IsActive] bit NOT NULL,
        CONSTRAINT [PK_Products] PRIMARY KEY ([ProductId]),
        CONSTRAINT [FK_Products_Categories_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES [Categories] ([CategoryId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Computers] (
        [ComputerId] int NOT NULL IDENTITY,
        [RoomId] int NOT NULL,
        [ComputerTypeId] int NOT NULL,
        [ComputerName] nvarchar(100) NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        CONSTRAINT [PK_Computers] PRIMARY KEY ([ComputerId]),
        CONSTRAINT [FK_Computers_ComputerRooms_RoomId] FOREIGN KEY ([RoomId]) REFERENCES [ComputerRooms] ([RoomId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Computers_ComputerTypes_ComputerTypeId] FOREIGN KEY ([ComputerTypeId]) REFERENCES [ComputerTypes] ([ComputerTypeId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [WalletTransactions] (
        [TransactionId] int NOT NULL IDENTITY,
        [CustomerId] int NOT NULL,
        [Amount] decimal(12,2) NOT NULL,
        [BalanceAfter] decimal(12,2) NOT NULL,
        [Type] nvarchar(50) NOT NULL,
        [Description] nvarchar(255) NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_WalletTransactions] PRIMARY KEY ([TransactionId]),
        CONSTRAINT [FK_WalletTransactions_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([CustomerId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [GameRanks] (
        [RankId] int NOT NULL IDENTITY,
        [GameId] int NOT NULL,
        [RankName] nvarchar(50) NOT NULL,
        [RankOrder] int NOT NULL,
        CONSTRAINT [PK_GameRanks] PRIMARY KEY ([RankId]),
        CONSTRAINT [FK_GameRanks_Games_GameId] FOREIGN KEY ([GameId]) REFERENCES [Games] ([GameId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Employees] (
        [EmployeeId] int NOT NULL IDENTITY,
        [RoleId] int NOT NULL,
        [FullName] nvarchar(150) NOT NULL,
        [Phone] nvarchar(20) NULL,
        [Username] nvarchar(50) NOT NULL,
        [PasswordHash] nvarchar(255) NOT NULL,
        [FailedLoginCount] int NOT NULL,
        [LockoutEnd] datetime2 NULL,
        [IsActive] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Employees] PRIMARY KEY ([EmployeeId]),
        CONSTRAINT [FK_Employees_Roles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [Roles] ([RoleId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [RolePermissions] (
        [RoleId] int NOT NULL,
        [PermissionId] int NOT NULL,
        CONSTRAINT [PK_RolePermissions] PRIMARY KEY ([RoleId], [PermissionId]),
        CONSTRAINT [FK_RolePermissions_Permissions_PermissionId] FOREIGN KEY ([PermissionId]) REFERENCES [Permissions] ([PermissionId]) ON DELETE CASCADE,
        CONSTRAINT [FK_RolePermissions_Roles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [Roles] ([RoleId]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [GamingSessions] (
        [GamingSessionId] int NOT NULL IDENTITY,
        [ComputerId] int NOT NULL,
        [CustomerId] int NOT NULL,
        [StartTime] datetime2 NOT NULL,
        [EndTime] datetime2 NULL,
        [LastChargedAt] datetime2 NULL,
        [TotalCost] decimal(12,2) NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        CONSTRAINT [PK_GamingSessions] PRIMARY KEY ([GamingSessionId]),
        CONSTRAINT [FK_GamingSessions_Computers_ComputerId] FOREIGN KEY ([ComputerId]) REFERENCES [Computers] ([ComputerId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_GamingSessions_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([CustomerId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [AuditLogs] (
        [LogId] int NOT NULL IDENTITY,
        [EmployeeId] int NULL,
        [EntityType] nvarchar(50) NOT NULL,
        [EntityId] int NOT NULL,
        [Action] nvarchar(255) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([LogId]),
        CONSTRAINT [FK_AuditLogs_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [ComputerMaintenance] (
        [MaintenanceId] int NOT NULL IDENTITY,
        [ComputerId] int NOT NULL,
        [EmployeeId] int NOT NULL,
        [Description] nvarchar(255) NULL,
        [StartTime] datetime2 NOT NULL,
        [EndTime] datetime2 NULL,
        [Status] nvarchar(50) NOT NULL,
        CONSTRAINT [PK_ComputerMaintenance] PRIMARY KEY ([MaintenanceId]),
        CONSTRAINT [FK_ComputerMaintenance_Computers_ComputerId] FOREIGN KEY ([ComputerId]) REFERENCES [Computers] ([ComputerId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ComputerMaintenance_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [CustomerStatusHistory] (
        [HistoryId] int NOT NULL IDENTITY,
        [CustomerId] int NOT NULL,
        [OldStatus] nvarchar(50) NULL,
        [NewStatus] nvarchar(50) NOT NULL,
        [Reason] nvarchar(255) NULL,
        [ChangedBy] int NOT NULL,
        [ChangedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_CustomerStatusHistory] PRIMARY KEY ([HistoryId]),
        CONSTRAINT [FK_CustomerStatusHistory_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([CustomerId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CustomerStatusHistory_Employees_ChangedBy] FOREIGN KEY ([ChangedBy]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Shifts] (
        [ShiftId] int NOT NULL IDENTITY,
        [EmployeeId] int NOT NULL,
        [StartTime] datetime2 NOT NULL,
        [EndTime] datetime2 NULL,
        CONSTRAINT [PK_Shifts] PRIMARY KEY ([ShiftId]),
        CONSTRAINT [FK_Shifts_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [StockReceipts] (
        [ReceiptId] int NOT NULL IDENTITY,
        [SupplierId] int NOT NULL,
        [EmployeeId] int NOT NULL,
        [ReceiptDate] datetime2 NOT NULL,
        [TotalAmount] decimal(12,2) NOT NULL,
        CONSTRAINT [PK_StockReceipts] PRIMARY KEY ([ReceiptId]),
        CONSTRAINT [FK_StockReceipts_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StockReceipts_Suppliers_SupplierId] FOREIGN KEY ([SupplierId]) REFERENCES [Suppliers] ([SupplierId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Tournaments] (
        [TournamentId] int NOT NULL IDENTITY,
        [GameId] int NOT NULL,
        [CreatedBy] int NOT NULL,
        [TournamentName] nvarchar(150) NOT NULL,
        [RegistrationStart] datetime2 NOT NULL,
        [RegistrationEnd] datetime2 NOT NULL,
        [StartTime] datetime2 NOT NULL,
        [EntryFee] decimal(12,2) NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        CONSTRAINT [PK_Tournaments] PRIMARY KEY ([TournamentId]),
        CONSTRAINT [FK_Tournaments_Employees_CreatedBy] FOREIGN KEY ([CreatedBy]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Tournaments_Games_GameId] FOREIGN KEY ([GameId]) REFERENCES [Games] ([GameId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Invoices] (
        [InvoiceId] int NOT NULL IDENTITY,
        [CustomerId] int NOT NULL,
        [GamingSessionId] int NULL,
        [EmployeeId] int NOT NULL,
        [PromotionId] int NULL,
        [InvoiceDate] datetime2 NOT NULL,
        [Subtotal] decimal(12,2) NOT NULL,
        [Discount] decimal(12,2) NOT NULL,
        [TotalAmount] decimal(12,2) NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        CONSTRAINT [PK_Invoices] PRIMARY KEY ([InvoiceId]),
        CONSTRAINT [FK_Invoices_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([CustomerId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Invoices_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Invoices_GamingSessions_GamingSessionId] FOREIGN KEY ([GamingSessionId]) REFERENCES [GamingSessions] ([GamingSessionId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Invoices_Promotions_PromotionId] FOREIGN KEY ([PromotionId]) REFERENCES [Promotions] ([PromotionId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Orders] (
        [OrderId] int NOT NULL IDENTITY,
        [CustomerId] int NOT NULL,
        [GamingSessionId] int NULL,
        [EmployeeId] int NOT NULL,
        [OrderTime] datetime2 NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        [TotalAmount] decimal(12,2) NOT NULL,
        CONSTRAINT [PK_Orders] PRIMARY KEY ([OrderId]),
        CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([CustomerId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Orders_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Orders_GamingSessions_GamingSessionId] FOREIGN KEY ([GamingSessionId]) REFERENCES [GamingSessions] ([GamingSessionId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [SessionCharges] (
        [ChargeId] int NOT NULL IDENTITY,
        [GamingSessionId] int NOT NULL,
        [StartTime] datetime2 NOT NULL,
        [EndTime] datetime2 NOT NULL,
        [Amount] decimal(12,2) NOT NULL,
        CONSTRAINT [PK_SessionCharges] PRIMARY KEY ([ChargeId]),
        CONSTRAINT [FK_SessionCharges_GamingSessions_GamingSessionId] FOREIGN KEY ([GamingSessionId]) REFERENCES [GamingSessions] ([GamingSessionId]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [StockReceiptDetails] (
        [ReceiptDetailId] int NOT NULL IDENTITY,
        [ReceiptId] int NOT NULL,
        [ProductId] int NOT NULL,
        [Quantity] int NOT NULL,
        [UnitCost] decimal(12,2) NOT NULL,
        CONSTRAINT [PK_StockReceiptDetails] PRIMARY KEY ([ReceiptDetailId]),
        CONSTRAINT [FK_StockReceiptDetails_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([ProductId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_StockReceiptDetails_StockReceipts_ReceiptId] FOREIGN KEY ([ReceiptId]) REFERENCES [StockReceipts] ([ReceiptId]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Teams] (
        [TeamId] int NOT NULL IDENTITY,
        [TournamentId] int NOT NULL,
        [TeamName] nvarchar(100) NOT NULL,
        [AvgSkillScore] decimal(6,2) NULL,
        CONSTRAINT [PK_Teams] PRIMARY KEY ([TeamId]),
        CONSTRAINT [FK_Teams_Tournaments_TournamentId] FOREIGN KEY ([TournamentId]) REFERENCES [Tournaments] ([TournamentId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [TournamentRegistrations] (
        [RegistrationId] int NOT NULL IDENTITY,
        [TournamentId] int NOT NULL,
        [CustomerId] int NOT NULL,
        [RankId] int NOT NULL,
        [PreferredRole] nvarchar(50) NULL,
        [WinRate] decimal(5,2) NOT NULL,
        [HoursPlayed] int NOT NULL,
        [SkillScore] decimal(6,2) NULL,
        [Status] nvarchar(50) NOT NULL,
        [RegisteredAt] datetime2 NOT NULL,
        CONSTRAINT [PK_TournamentRegistrations] PRIMARY KEY ([RegistrationId]),
        CONSTRAINT [FK_TournamentRegistrations_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([CustomerId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_TournamentRegistrations_GameRanks_RankId] FOREIGN KEY ([RankId]) REFERENCES [GameRanks] ([RankId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_TournamentRegistrations_Tournaments_TournamentId] FOREIGN KEY ([TournamentId]) REFERENCES [Tournaments] ([TournamentId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [InvoiceDetails] (
        [InvoiceDetailId] int NOT NULL IDENTITY,
        [InvoiceId] int NOT NULL,
        [ItemType] nvarchar(50) NOT NULL,
        [Description] nvarchar(255) NOT NULL,
        [Quantity] int NOT NULL,
        [UnitPrice] decimal(12,2) NOT NULL,
        [Amount] decimal(12,2) NOT NULL,
        CONSTRAINT [PK_InvoiceDetails] PRIMARY KEY ([InvoiceDetailId]),
        CONSTRAINT [FK_InvoiceDetails_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([InvoiceId]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [Payments] (
        [PaymentId] int NOT NULL IDENTITY,
        [InvoiceId] int NOT NULL,
        [WalletTransactionId] int NULL,
        [Amount] decimal(12,2) NOT NULL,
        [Method] nvarchar(50) NOT NULL,
        [PaymentTime] datetime2 NOT NULL,
        [Status] nvarchar(50) NOT NULL,
        CONSTRAINT [PK_Payments] PRIMARY KEY ([PaymentId]),
        CONSTRAINT [FK_Payments_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([InvoiceId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Payments_WalletTransactions_WalletTransactionId] FOREIGN KEY ([WalletTransactionId]) REFERENCES [WalletTransactions] ([TransactionId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [InventoryTransactions] (
        [InvTransId] int NOT NULL IDENTITY,
        [ProductId] int NOT NULL,
        [EmployeeId] int NOT NULL,
        [Type] nvarchar(50) NOT NULL,
        [Quantity] int NOT NULL,
        [ReferenceType] nvarchar(50) NOT NULL,
        [ReceiptId] int NULL,
        [OrderId] int NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_InventoryTransactions] PRIMARY KEY ([InvTransId]),
        CONSTRAINT [FK_InventoryTransactions_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_InventoryTransactions_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([OrderId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_InventoryTransactions_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([ProductId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_InventoryTransactions_StockReceipts_ReceiptId] FOREIGN KEY ([ReceiptId]) REFERENCES [StockReceipts] ([ReceiptId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [InvoiceOrders] (
        [InvoiceId] int NOT NULL,
        [OrderId] int NOT NULL,
        CONSTRAINT [PK_InvoiceOrders] PRIMARY KEY ([InvoiceId], [OrderId]),
        CONSTRAINT [FK_InvoiceOrders_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([InvoiceId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_InvoiceOrders_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([OrderId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [OrderDetails] (
        [OrderDetailId] int NOT NULL IDENTITY,
        [OrderId] int NOT NULL,
        [ProductId] int NOT NULL,
        [Quantity] int NOT NULL,
        [UnitPrice] decimal(12,2) NOT NULL,
        CONSTRAINT [PK_OrderDetails] PRIMARY KEY ([OrderDetailId]),
        CONSTRAINT [FK_OrderDetails_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([OrderId]) ON DELETE CASCADE,
        CONSTRAINT [FK_OrderDetails_Products_ProductId] FOREIGN KEY ([ProductId]) REFERENCES [Products] ([ProductId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [OrderStatusHistory] (
        [HistoryId] int NOT NULL IDENTITY,
        [OrderId] int NOT NULL,
        [OldStatus] nvarchar(50) NULL,
        [NewStatus] nvarchar(50) NOT NULL,
        [ChangedBy] int NOT NULL,
        [ChangedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_OrderStatusHistory] PRIMARY KEY ([HistoryId]),
        CONSTRAINT [FK_OrderStatusHistory_Employees_ChangedBy] FOREIGN KEY ([ChangedBy]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_OrderStatusHistory_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([OrderId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE TABLE [TeamMembers] (
        [TeamId] int NOT NULL,
        [RegistrationId] int NOT NULL,
        [AssignedRole] nvarchar(50) NULL,
        CONSTRAINT [PK_TeamMembers] PRIMARY KEY ([TeamId], [RegistrationId]),
        CONSTRAINT [FK_TeamMembers_Teams_TeamId] FOREIGN KEY ([TeamId]) REFERENCES [Teams] ([TeamId]) ON DELETE CASCADE,
        CONSTRAINT [FK_TeamMembers_TournamentRegistrations_RegistrationId] FOREIGN KEY ([RegistrationId]) REFERENCES [TournamentRegistrations] ([RegistrationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_EmployeeId] ON [AuditLogs] ([EmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ComputerMaintenance_ComputerId] ON [ComputerMaintenance] ([ComputerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_ComputerMaintenance_EmployeeId] ON [ComputerMaintenance] ([EmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Computers_ComputerTypeId] ON [Computers] ([ComputerTypeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Computers_RoomId_ComputerName] ON [Computers] ([RoomId], [ComputerName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Customers_Phone] ON [Customers] ([Phone]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CustomerStatusHistory_ChangedBy] ON [CustomerStatusHistory] ([ChangedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_CustomerStatusHistory_CustomerId] ON [CustomerStatusHistory] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Employees_RoleId] ON [Employees] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Employees_Username] ON [Employees] ([Username]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_GameRanks_GameId_RankName] ON [GameRanks] ([GameId], [RankName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_GamingSessions_ComputerId] ON [GamingSessions] ([ComputerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_GamingSessions_CustomerId] ON [GamingSessions] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InventoryTransactions_EmployeeId] ON [InventoryTransactions] ([EmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InventoryTransactions_OrderId] ON [InventoryTransactions] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InventoryTransactions_ProductId] ON [InventoryTransactions] ([ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InventoryTransactions_ReceiptId] ON [InventoryTransactions] ([ReceiptId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InvoiceDetails_InvoiceId] ON [InvoiceDetails] ([InvoiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_InvoiceOrders_OrderId] ON [InvoiceOrders] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Invoices_CustomerId] ON [Invoices] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Invoices_EmployeeId] ON [Invoices] ([EmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Invoices_GamingSessionId] ON [Invoices] ([GamingSessionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Invoices_PromotionId] ON [Invoices] ([PromotionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OrderDetails_OrderId] ON [OrderDetails] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OrderDetails_ProductId] ON [OrderDetails] ([ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Orders_EmployeeId] ON [Orders] ([EmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Orders_GamingSessionId] ON [Orders] ([GamingSessionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OrderStatusHistory_ChangedBy] ON [OrderStatusHistory] ([ChangedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_OrderStatusHistory_OrderId] ON [OrderStatusHistory] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payments_InvoiceId] ON [Payments] ([InvoiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Payments_WalletTransactionId] ON [Payments] ([WalletTransactionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Permissions_PermissionName] ON [Permissions] ([PermissionName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Products_CategoryId] ON [Products] ([CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_RolePermissions_PermissionId] ON [RolePermissions] ([PermissionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Roles_RoleName] ON [Roles] ([RoleName]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_SessionCharges_GamingSessionId] ON [SessionCharges] ([GamingSessionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Shifts_EmployeeId] ON [Shifts] ([EmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StockReceiptDetails_ProductId] ON [StockReceiptDetails] ([ProductId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StockReceiptDetails_ReceiptId] ON [StockReceiptDetails] ([ReceiptId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StockReceipts_EmployeeId] ON [StockReceipts] ([EmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_StockReceipts_SupplierId] ON [StockReceipts] ([SupplierId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_TeamMembers_RegistrationId] ON [TeamMembers] ([RegistrationId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Teams_TournamentId] ON [Teams] ([TournamentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_TournamentRegistrations_CustomerId] ON [TournamentRegistrations] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_TournamentRegistrations_RankId] ON [TournamentRegistrations] ([RankId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_TournamentRegistrations_TournamentId_CustomerId] ON [TournamentRegistrations] ([TournamentId], [CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Tournaments_CreatedBy] ON [Tournaments] ([CreatedBy]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Tournaments_GameId] ON [Tournaments] ([GameId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_WalletTransactions_CustomerId] ON [WalletTransactions] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102065247_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261102065247_InitialCreate', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102073816_CustomerPasswordAuthentication'
)
BEGIN
    ALTER TABLE [Customers] ADD [FailedLoginCount] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102073816_CustomerPasswordAuthentication'
)
BEGIN
    ALTER TABLE [Customers] ADD [LockoutEnd] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102073816_CustomerPasswordAuthentication'
)
BEGIN
    ALTER TABLE [Customers] ADD [PasswordHash] nvarchar(255) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102073816_CustomerPasswordAuthentication'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261102073816_CustomerPasswordAuthentication', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102083200_RemoveCustomerLoginLockout'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Customers]') AND [c].[name] = N'FailedLoginCount');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [Customers] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [Customers] DROP COLUMN [FailedLoginCount];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102083200_RemoveCustomerLoginLockout'
)
BEGIN
    DECLARE @var1 nvarchar(max);
    SELECT @var1 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Customers]') AND [c].[name] = N'LockoutEnd');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [Customers] DROP CONSTRAINT ' + @var1 + ';');
    ALTER TABLE [Customers] DROP COLUMN [LockoutEnd];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102083200_RemoveCustomerLoginLockout'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261102083200_RemoveCustomerLoginLockout', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102084459_RemoveEmployeeLoginLockout'
)
BEGIN
    DECLARE @var2 nvarchar(max);
    SELECT @var2 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Employees]') AND [c].[name] = N'FailedLoginCount');
    IF @var2 IS NOT NULL EXEC(N'ALTER TABLE [Employees] DROP CONSTRAINT ' + @var2 + ';');
    ALTER TABLE [Employees] DROP COLUMN [FailedLoginCount];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102084459_RemoveEmployeeLoginLockout'
)
BEGIN
    DECLARE @var3 nvarchar(max);
    SELECT @var3 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Employees]') AND [c].[name] = N'LockoutEnd');
    IF @var3 IS NOT NULL EXEC(N'ALTER TABLE [Employees] DROP CONSTRAINT ' + @var3 + ';');
    ALTER TABLE [Employees] DROP COLUMN [LockoutEnd];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261102084459_RemoveEmployeeLoginLockout'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261102084459_RemoveEmployeeLoginLockout', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    SET ANSI_WARNINGS ON;
    SET ANSI_NULLS ON;
    SET QUOTED_IDENTIFIER ON;
    SET ANSI_PADDING ON;
    SET CONCAT_NULL_YIELDS_NULL ON;
    SET ARITHABORT ON;
    SET NUMERIC_ROUNDABORT OFF;
    IF EXISTS (SELECT 1 FROM [dbo].[WalletTransactions] WHERE [BalanceAfter] <> ROUND([BalanceAfter], 0)) THROW 51001, 'SCRUM13: fractional VND in WalletTransactions.BalanceAfter; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[WalletTransactions] WHERE [Amount] <> ROUND([Amount], 0)) THROW 51001, 'SCRUM13: fractional VND in WalletTransactions.Amount; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[StockReceipts] WHERE [TotalAmount] <> ROUND([TotalAmount], 0)) THROW 51001, 'SCRUM13: fractional VND in StockReceipts.TotalAmount; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[StockReceiptDetails] WHERE [UnitCost] <> ROUND([UnitCost], 0)) THROW 51001, 'SCRUM13: fractional VND in StockReceiptDetails.UnitCost; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[SessionCharges] WHERE [Amount] <> ROUND([Amount], 0)) THROW 51001, 'SCRUM13: fractional VND in SessionCharges.Amount; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[Products] WHERE [Price] <> ROUND([Price], 0)) THROW 51001, 'SCRUM13: fractional VND in Products.Price; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[Payments] WHERE [Amount] <> ROUND([Amount], 0)) THROW 51001, 'SCRUM13: fractional VND in Payments.Amount; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[Orders] WHERE [TotalAmount] <> ROUND([TotalAmount], 0)) THROW 51001, 'SCRUM13: fractional VND in Orders.TotalAmount; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[OrderDetails] WHERE [UnitPrice] <> ROUND([UnitPrice], 0)) THROW 51001, 'SCRUM13: fractional VND in OrderDetails.UnitPrice; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[Invoices] WHERE [TotalAmount] <> ROUND([TotalAmount], 0)) THROW 51001, 'SCRUM13: fractional VND in Invoices.TotalAmount; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[Invoices] WHERE [Subtotal] <> ROUND([Subtotal], 0)) THROW 51001, 'SCRUM13: fractional VND in Invoices.Subtotal; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[Invoices] WHERE [Discount] <> ROUND([Discount], 0)) THROW 51001, 'SCRUM13: fractional VND in Invoices.Discount; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[InvoiceDetails] WHERE [UnitPrice] <> ROUND([UnitPrice], 0)) THROW 51001, 'SCRUM13: fractional VND in InvoiceDetails.UnitPrice; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[InvoiceDetails] WHERE [Amount] <> ROUND([Amount], 0)) THROW 51001, 'SCRUM13: fractional VND in InvoiceDetails.Amount; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[GamingSessions] WHERE [TotalCost] <> ROUND([TotalCost], 0)) THROW 51001, 'SCRUM13: fractional VND in GamingSessions.TotalCost; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[Customers] WHERE [WalletBalance] <> ROUND([WalletBalance], 0)) THROW 51001, 'SCRUM13: fractional VND in Customers.WalletBalance; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[ComputerTypes] WHERE [PricePerHour] <> ROUND([PricePerHour], 0)) THROW 51001, 'SCRUM13: fractional VND in ComputerTypes.PricePerHour; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[InventoryTransactions]) THROW 51002, 'SCRUM13: InventoryTransactions has legacy rows requiring verified source/snapshot/time backfill; migration stopped without resetting data.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[Promotions]) THROW 51002, 'SCRUM13: Promotions has legacy rows requiring verified source/snapshot/time backfill; migration stopped without resetting data.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[Orders]) THROW 51002, 'SCRUM13: Orders has legacy rows requiring verified source/snapshot/time backfill; migration stopped without resetting data.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[OrderDetails]) THROW 51002, 'SCRUM13: OrderDetails has legacy rows requiring verified source/snapshot/time backfill; migration stopped without resetting data.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[Invoices]) THROW 51002, 'SCRUM13: Invoices has legacy rows requiring verified source/snapshot/time backfill; migration stopped without resetting data.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[InvoiceDetails]) THROW 51002, 'SCRUM13: InvoiceDetails has legacy rows requiring verified source/snapshot/time backfill; migration stopped without resetting data.', 1;
    IF EXISTS (SELECT 1 FROM [dbo].[Payments]) THROW 51002, 'SCRUM13: Payments has legacy rows requiring verified source/snapshot/time backfill; migration stopped without resetting data.', 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [InvoiceDetails] DROP CONSTRAINT [FK_InvoiceDetails_Invoices_InvoiceId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [OrderDetails] DROP CONSTRAINT [FK_OrderDetails_Orders_OrderId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] DROP CONSTRAINT [FK_Payments_Invoices_InvoiceId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] DROP CONSTRAINT [FK_Payments_WalletTransactions_WalletTransactionId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DROP INDEX [IX_Payments_WalletTransactionId] ON [Payments];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DROP INDEX [IX_InvoiceOrders_OrderId] ON [InvoiceOrders];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var4 nvarchar(max);
    SELECT @var4 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[WalletTransactions]') AND [c].[name] = N'BalanceAfter');
    IF @var4 IS NOT NULL EXEC(N'ALTER TABLE [WalletTransactions] DROP CONSTRAINT ' + @var4 + ';');
    ALTER TABLE [WalletTransactions] ALTER COLUMN [BalanceAfter] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var5 nvarchar(max);
    SELECT @var5 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[WalletTransactions]') AND [c].[name] = N'Amount');
    IF @var5 IS NOT NULL EXEC(N'ALTER TABLE [WalletTransactions] DROP CONSTRAINT ' + @var5 + ';');
    ALTER TABLE [WalletTransactions] ALTER COLUMN [Amount] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var6 nvarchar(max);
    SELECT @var6 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[StockReceipts]') AND [c].[name] = N'TotalAmount');
    IF @var6 IS NOT NULL EXEC(N'ALTER TABLE [StockReceipts] DROP CONSTRAINT ' + @var6 + ';');
    ALTER TABLE [StockReceipts] ALTER COLUMN [TotalAmount] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var7 nvarchar(max);
    SELECT @var7 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[StockReceiptDetails]') AND [c].[name] = N'UnitCost');
    IF @var7 IS NOT NULL EXEC(N'ALTER TABLE [StockReceiptDetails] DROP CONSTRAINT ' + @var7 + ';');
    ALTER TABLE [StockReceiptDetails] ALTER COLUMN [UnitCost] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var8 nvarchar(max);
    SELECT @var8 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[SessionCharges]') AND [c].[name] = N'Amount');
    IF @var8 IS NOT NULL EXEC(N'ALTER TABLE [SessionCharges] DROP CONSTRAINT ' + @var8 + ';');
    ALTER TABLE [SessionCharges] ALTER COLUMN [Amount] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var9 nvarchar(max);
    SELECT @var9 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Promotions]') AND [c].[name] = N'StartDate');
    IF @var9 IS NOT NULL EXEC(N'ALTER TABLE [Promotions] DROP CONSTRAINT ' + @var9 + ';');
    ALTER TABLE [Promotions] ALTER COLUMN [StartDate] datetimeoffset NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var10 nvarchar(max);
    SELECT @var10 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Promotions]') AND [c].[name] = N'EndDate');
    IF @var10 IS NOT NULL EXEC(N'ALTER TABLE [Promotions] DROP CONSTRAINT ' + @var10 + ';');
    ALTER TABLE [Promotions] ALTER COLUMN [EndDate] datetimeoffset NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var11 nvarchar(max);
    SELECT @var11 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Promotions]') AND [c].[name] = N'DiscountValue');
    IF @var11 IS NOT NULL EXEC(N'ALTER TABLE [Promotions] DROP CONSTRAINT ' + @var11 + ';');
    ALTER TABLE [Promotions] ALTER COLUMN [DiscountValue] decimal(18,2) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var12 nvarchar(max);
    SELECT @var12 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Promotions]') AND [c].[name] = N'DiscountType');
    IF @var12 IS NOT NULL EXEC(N'ALTER TABLE [Promotions] DROP CONSTRAINT ' + @var12 + ';');
    ALTER TABLE [Promotions] ALTER COLUMN [DiscountType] nvarchar(10) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Promotions] ADD [Code] nvarchar(50) COLLATE Latin1_General_100_CI_AS NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Promotions] ADD [MaxDiscountAmount] decimal(18,0) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Promotions] ADD [MinOrderAmount] decimal(18,0) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Promotions] ADD [PerCustomerUsageLimit] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Promotions] ADD [TotalUsageLimit] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var13 nvarchar(max);
    SELECT @var13 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Products]') AND [c].[name] = N'Price');
    IF @var13 IS NOT NULL EXEC(N'ALTER TABLE [Products] DROP CONSTRAINT ' + @var13 + ';');
    ALTER TABLE [Products] ALTER COLUMN [Price] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var14 nvarchar(max);
    SELECT @var14 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Payments]') AND [c].[name] = N'Status');
    IF @var14 IS NOT NULL EXEC(N'ALTER TABLE [Payments] DROP CONSTRAINT ' + @var14 + ';');
    ALTER TABLE [Payments] ALTER COLUMN [Status] nvarchar(10) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var15 nvarchar(max);
    SELECT @var15 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Payments]') AND [c].[name] = N'PaymentTime');
    IF @var15 IS NOT NULL EXEC(N'ALTER TABLE [Payments] DROP CONSTRAINT ' + @var15 + ';');
    ALTER TABLE [Payments] ALTER COLUMN [PaymentTime] datetimeoffset NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var16 nvarchar(max);
    SELECT @var16 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Payments]') AND [c].[name] = N'Method');
    IF @var16 IS NOT NULL EXEC(N'ALTER TABLE [Payments] DROP CONSTRAINT ' + @var16 + ';');
    ALTER TABLE [Payments] ALTER COLUMN [Method] nvarchar(10) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var17 nvarchar(max);
    SELECT @var17 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Payments]') AND [c].[name] = N'InvoiceId');
    IF @var17 IS NOT NULL EXEC(N'ALTER TABLE [Payments] DROP CONSTRAINT ' + @var17 + ';');
    ALTER TABLE [Payments] ALTER COLUMN [InvoiceId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var18 nvarchar(max);
    SELECT @var18 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Payments]') AND [c].[name] = N'Amount');
    IF @var18 IS NOT NULL EXEC(N'ALTER TABLE [Payments] DROP CONSTRAINT ' + @var18 + ';');
    ALTER TABLE [Payments] ALTER COLUMN [Amount] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD [ConfirmedAt] datetimeoffset NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD [CreatedAt] datetimeoffset NOT NULL DEFAULT '0001-01-01T00:00:00.0000000+00:00';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD [GatewayTransactionId] nvarchar(50) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD [MerchantTransactionId] nvarchar(40) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD [OperationKey] nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD [OrderDetailId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD [OrderId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD [PaymentTimeBasis] nvarchar(12) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD [ProviderOccurredAt] datetimeoffset NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD [Reason] nvarchar(250) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD [RefundOfPaymentId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD [SessionChargeId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD [Type] nvarchar(10) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var19 nvarchar(max);
    SELECT @var19 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Orders]') AND [c].[name] = N'TotalAmount');
    IF @var19 IS NOT NULL EXEC(N'ALTER TABLE [Orders] DROP CONSTRAINT ' + @var19 + ';');
    ALTER TABLE [Orders] ALTER COLUMN [TotalAmount] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Orders] ADD [DiscountAmount] decimal(18,0) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Orders] ADD [VoucherCodeSnapshot] nvarchar(50) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Orders] ADD [VoucherDiscountTypeSnapshot] nvarchar(10) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Orders] ADD [VoucherDiscountValueSnapshot] decimal(18,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var20 nvarchar(max);
    SELECT @var20 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[OrderDetails]') AND [c].[name] = N'UnitPrice');
    IF @var20 IS NOT NULL EXEC(N'ALTER TABLE [OrderDetails] DROP CONSTRAINT ' + @var20 + ';');
    ALTER TABLE [OrderDetails] ALTER COLUMN [UnitPrice] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [OrderDetails] ADD [DiscountAmount] decimal(18,0) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [OrderDetails] ADD [ProductNameSnapshot] nvarchar(150) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var21 nvarchar(max);
    SELECT @var21 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Invoices]') AND [c].[name] = N'TotalAmount');
    IF @var21 IS NOT NULL EXEC(N'ALTER TABLE [Invoices] DROP CONSTRAINT ' + @var21 + ';');
    ALTER TABLE [Invoices] ALTER COLUMN [TotalAmount] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var22 nvarchar(max);
    SELECT @var22 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Invoices]') AND [c].[name] = N'Subtotal');
    IF @var22 IS NOT NULL EXEC(N'ALTER TABLE [Invoices] DROP CONSTRAINT ' + @var22 + ';');
    ALTER TABLE [Invoices] ALTER COLUMN [Subtotal] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var23 nvarchar(max);
    SELECT @var23 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Invoices]') AND [c].[name] = N'Discount');
    IF @var23 IS NOT NULL EXEC(N'ALTER TABLE [Invoices] DROP CONSTRAINT ' + @var23 + ';');
    ALTER TABLE [Invoices] ALTER COLUMN [Discount] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var24 nvarchar(max);
    SELECT @var24 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[InvoiceDetails]') AND [c].[name] = N'UnitPrice');
    IF @var24 IS NOT NULL EXEC(N'ALTER TABLE [InvoiceDetails] DROP CONSTRAINT ' + @var24 + ';');
    ALTER TABLE [InvoiceDetails] ALTER COLUMN [UnitPrice] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var25 nvarchar(max);
    SELECT @var25 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[InvoiceDetails]') AND [c].[name] = N'Amount');
    IF @var25 IS NOT NULL EXEC(N'ALTER TABLE [InvoiceDetails] DROP CONSTRAINT ' + @var25 + ';');
    ALTER TABLE [InvoiceDetails] ALTER COLUMN [Amount] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [InvoiceDetails] ADD [OrderDetailId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [InvoiceDetails] ADD [SessionChargeId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var26 nvarchar(max);
    SELECT @var26 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[InventoryTransactions]') AND [c].[name] = N'EmployeeId');
    IF @var26 IS NOT NULL EXEC(N'ALTER TABLE [InventoryTransactions] DROP CONSTRAINT ' + @var26 + ';');
    ALTER TABLE [InventoryTransactions] ALTER COLUMN [EmployeeId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var27 nvarchar(max);
    SELECT @var27 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[InventoryTransactions]') AND [c].[name] = N'CreatedAt');
    IF @var27 IS NOT NULL EXEC(N'ALTER TABLE [InventoryTransactions] DROP CONSTRAINT ' + @var27 + ';');
    ALTER TABLE [InventoryTransactions] ALTER COLUMN [CreatedAt] datetimeoffset NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [InventoryTransactions] ADD [After] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [InventoryTransactions] ADD [Before] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [InventoryTransactions] ADD [OrderDetailId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [InventoryTransactions] ADD [Reason] nvarchar(200) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var28 nvarchar(max);
    SELECT @var28 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[GamingSessions]') AND [c].[name] = N'TotalCost');
    IF @var28 IS NOT NULL EXEC(N'ALTER TABLE [GamingSessions] DROP CONSTRAINT ' + @var28 + ';');
    ALTER TABLE [GamingSessions] ALTER COLUMN [TotalCost] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var29 nvarchar(max);
    SELECT @var29 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Customers]') AND [c].[name] = N'WalletBalance');
    IF @var29 IS NOT NULL EXEC(N'ALTER TABLE [Customers] DROP CONSTRAINT ' + @var29 + ';');
    ALTER TABLE [Customers] ALTER COLUMN [WalletBalance] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    DECLARE @var30 nvarchar(max);
    SELECT @var30 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[ComputerTypes]') AND [c].[name] = N'PricePerHour');
    IF @var30 IS NOT NULL EXEC(N'ALTER TABLE [ComputerTypes] DROP CONSTRAINT ' + @var30 + ';');
    ALTER TABLE [ComputerTypes] ALTER COLUMN [PricePerHour] decimal(18,0) NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    CREATE TABLE [InvoiceIssueRequests] (
        [OperationKey] nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [RequestHash] char(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [InvoiceId] int NOT NULL,
        CONSTRAINT [PK_InvoiceIssueRequests] PRIMARY KEY ([OperationKey]),
        CONSTRAINT [CK_InvoiceIssueRequests_Hash] CHECK (LEN([RequestHash]) = 64 AND [RequestHash] NOT LIKE '%[^0-9a-f]%' COLLATE Latin1_General_100_BIN2),
        CONSTRAINT [CK_InvoiceIssueRequests_Key] CHECK (LEN([OperationKey]) BETWEEN 1 AND 100 AND [OperationKey] NOT LIKE '%[^-A-Za-z0-9:_]%' COLLATE Latin1_General_100_BIN2),
        CONSTRAINT [FK_InvoiceIssueRequests_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([InvoiceId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    CREATE TABLE [PromotionUsages] (
        [PromotionUsageId] int NOT NULL IDENTITY,
        [PromotionId] int NOT NULL,
        [OrderId] int NOT NULL,
        [CustomerId] int NOT NULL,
        [UsedAt] datetimeoffset NOT NULL,
        [ReleasedAt] datetimeoffset NULL,
        CONSTRAINT [PK_PromotionUsages] PRIMARY KEY ([PromotionUsageId]),
        CONSTRAINT [CK_PromotionUsages_Release] CHECK ([ReleasedAt] IS NULL OR [ReleasedAt] >= [UsedAt]),
        CONSTRAINT [FK_PromotionUsages_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([CustomerId]),
        CONSTRAINT [FK_PromotionUsages_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([OrderId]),
        CONSTRAINT [FK_PromotionUsages_Promotions_PromotionId] FOREIGN KEY ([PromotionId]) REFERENCES [Promotions] ([PromotionId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    CREATE TABLE [RefundAttempts] (
        [RefundAttemptId] int NOT NULL IDENTITY,
        [PaymentId] int NOT NULL,
        [ProviderAppId] int NOT NULL,
        [MerchantRefundId] nvarchar(45) NOT NULL,
        [GatewayRefundId] nvarchar(50) NULL,
        [Status] nvarchar(10) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [LastQueriedAt] datetimeoffset NULL,
        [LastApi] nvarchar(12) NULL,
        [LastReturnCode] int NULL,
        [LastSubReturnCode] int NULL,
        CONSTRAINT [PK_RefundAttempts] PRIMARY KEY ([RefundAttemptId]),
        CONSTRAINT [CK_RefundAttempts_Values] CHECK ([ProviderAppId] > 0 AND LEN(LTRIM(RTRIM([MerchantRefundId]))) > 0 AND [Status] IN ('Created','Submitted','Processing','NotFound','Failed','Succeeded') AND ([LastApi] IS NULL OR [LastApi] IN ('Refund','QueryRefund'))),
        CONSTRAINT [FK_RefundAttempts_Payments_PaymentId] FOREIGN KEY ([PaymentId]) REFERENCES [Payments] ([PaymentId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Promotions_Code] ON [Promotions] ([Code]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [Promotions] ADD CONSTRAINT [CK_Promotions_Code] CHECK (LEN([Code]) BETWEEN 1 AND 50 AND [Code] COLLATE Latin1_General_100_BIN2 NOT LIKE ''%[^-A-Z0-9_]%'' COLLATE Latin1_General_100_BIN2)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [Promotions] ADD CONSTRAINT [CK_Promotions_Dates] CHECK ([StartDate] < [EndDate])');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [Promotions] ADD CONSTRAINT [CK_Promotions_Discount] CHECK (([DiscountType] = ''Percent'' AND [DiscountValue] > 0 AND [DiscountValue] <= 100) OR ([DiscountType] = ''Fixed'' AND [DiscountValue] > 0 AND [DiscountValue] = ROUND([DiscountValue], 0)))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [Promotions] ADD CONSTRAINT [CK_Promotions_Limits] CHECK ([MinOrderAmount] >= 0 AND ([MaxDiscountAmount] IS NULL OR [MaxDiscountAmount] > 0) AND ([TotalUsageLimit] IS NULL OR [TotalUsageLimit] > 0) AND ([PerCustomerUsageLimit] IS NULL OR [PerCustomerUsageLimit] > 0))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [Products] ADD CONSTRAINT [CK_Products_Values] CHECK ([Stock] >= 0 AND [Price] >= 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Payments_Method_GatewayTransactionId] ON [Payments] ([Method], [GatewayTransactionId]) WHERE [GatewayTransactionId] IS NOT NULL AND [Type] = ''Payment''');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Payments_Method_MerchantTransactionId] ON [Payments] ([Method], [MerchantTransactionId]) WHERE [MerchantTransactionId] IS NOT NULL AND [Type] = ''Payment''');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Payments_OperationKey] ON [Payments] ([OperationKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    CREATE INDEX [IX_Payments_OrderDetailId] ON [Payments] ([OrderDetailId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    CREATE INDEX [IX_Payments_OrderId] ON [Payments] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    CREATE INDEX [IX_Payments_RefundOfPaymentId_Status] ON [Payments] ([RefundOfPaymentId], [Status]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    CREATE INDEX [IX_Payments_SessionChargeId] ON [Payments] ([SessionChargeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Payments_WalletTransactionId] ON [Payments] ([WalletTransactionId]) WHERE [WalletTransactionId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [Payments] ADD CONSTRAINT [CK_Payments_Method] CHECK (([Method] <> ''Wallet'' OR [Status] <> ''Succeeded'' OR [WalletTransactionId] IS NOT NULL) AND ([Method] <> ''ZaloPay'' OR [Type] <> ''Payment'' OR ([MerchantTransactionId] IS NOT NULL AND LEN(LTRIM(RTRIM([MerchantTransactionId]))) > 0 AND ([Status] <> ''Succeeded'' OR ([GatewayTransactionId] IS NOT NULL AND LEN(LTRIM(RTRIM([GatewayTransactionId]))) > 0)))))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [Payments] ADD CONSTRAINT [CK_Payments_Source] CHECK (([OrderId] IS NOT NULL AND [SessionChargeId] IS NULL) OR ([OrderId] IS NULL AND [SessionChargeId] IS NOT NULL))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [Payments] ADD CONSTRAINT [CK_Payments_Time] CHECK (([Status] = ''Succeeded'' AND [PaymentTime] IS NOT NULL AND [ConfirmedAt] IS NOT NULL AND [PaymentTimeBasis] IS NOT NULL AND ([PaymentTimeBasis] = ''Source'' OR ([PaymentTimeBasis] = ''Confirmation'' AND [PaymentTime] = [ConfirmedAt]))) OR ([Status] <> ''Succeeded'' AND [PaymentTime] IS NULL AND [ConfirmedAt] IS NULL AND [PaymentTimeBasis] IS NULL))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [Payments] ADD CONSTRAINT [CK_Payments_Type] CHECK (([Type] = ''Payment'' AND [RefundOfPaymentId] IS NULL AND [OrderDetailId] IS NULL) OR ([Type] = ''Refund'' AND [RefundOfPaymentId] IS NOT NULL AND [RefundOfPaymentId] <> [PaymentId] AND [Reason] IS NOT NULL AND LEN(LTRIM(RTRIM([Reason]))) > 0 AND [Status] <> ''Expired''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [Payments] ADD CONSTRAINT [CK_Payments_Values] CHECK ([Amount] > 0 AND [Method] IN (''Wallet'',''Cash'',''ZaloPay'') AND [Status] IN (''Pending'',''Succeeded'',''Failed'',''Expired'') AND LEN(LTRIM(RTRIM([OperationKey]))) > 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [Orders] ADD CONSTRAINT [CK_Orders_Amounts] CHECK ([TotalAmount] >= 0 AND [DiscountAmount] >= 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [Orders] ADD CONSTRAINT [CK_Orders_VoucherSnapshot] CHECK (([VoucherCodeSnapshot] IS NULL AND [VoucherDiscountTypeSnapshot] IS NULL AND [VoucherDiscountValueSnapshot] IS NULL AND [DiscountAmount] = 0) OR ([VoucherCodeSnapshot] IS NOT NULL AND LEN(LTRIM(RTRIM([VoucherCodeSnapshot]))) > 0 AND [VoucherDiscountTypeSnapshot] IS NOT NULL AND [VoucherDiscountValueSnapshot] IS NOT NULL AND (([VoucherDiscountTypeSnapshot] = ''Percent'' AND [VoucherDiscountValueSnapshot] > 0 AND [VoucherDiscountValueSnapshot] <= 100) OR ([VoucherDiscountTypeSnapshot] = ''Fixed'' AND [VoucherDiscountValueSnapshot] > 0 AND [VoucherDiscountValueSnapshot] = ROUND([VoucherDiscountValueSnapshot], 0)))))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [OrderDetails] ADD CONSTRAINT [CK_OrderDetails_NameSnapshot] CHECK (LEN(LTRIM(RTRIM([ProductNameSnapshot]))) > 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [OrderDetails] ADD CONSTRAINT [CK_OrderDetails_Values] CHECK ([Quantity] > 0 AND [UnitPrice] >= 0 AND [DiscountAmount] >= 0 AND [DiscountAmount] <= [UnitPrice] * [Quantity])');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [Invoices] ADD CONSTRAINT [CK_Invoices_Amounts] CHECK ([Subtotal] >= 0 AND [Discount] >= 0 AND [Discount] <= [Subtotal] AND [TotalAmount] = [Subtotal] - [Discount])');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [Invoices] ADD CONSTRAINT [CK_Invoices_Status] CHECK ([Status] IN (''Unpaid'',''Paid'',''Cancelled''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    CREATE UNIQUE INDEX [IX_InvoiceOrders_OrderId] ON [InvoiceOrders] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_InvoiceDetails_OrderDetailId] ON [InvoiceDetails] ([OrderDetailId]) WHERE [OrderDetailId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_InvoiceDetails_SessionChargeId] ON [InvoiceDetails] ([SessionChargeId]) WHERE [SessionChargeId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [InvoiceDetails] ADD CONSTRAINT [CK_InvoiceDetails_Source] CHECK (([OrderDetailId] IS NOT NULL AND [SessionChargeId] IS NULL) OR ([OrderDetailId] IS NULL AND [SessionChargeId] IS NOT NULL))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [InvoiceDetails] ADD CONSTRAINT [CK_InvoiceDetails_Values] CHECK ([Quantity] > 0 AND [UnitPrice] >= 0 AND [Amount] >= 0 AND [Amount] <= [UnitPrice] * [Quantity])');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_InventoryTransactions_OrderDetailId_Type] ON [InventoryTransactions] ([OrderDetailId], [Type]) WHERE [OrderDetailId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [InventoryTransactions] ADD CONSTRAINT [CK_InventoryTransactions_Reason] CHECK (LEN(LTRIM(RTRIM([Reason]))) BETWEEN 1 AND 200)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [InventoryTransactions] ADD CONSTRAINT [CK_InventoryTransactions_Type] CHECK ((([Type] IN (''Receive'',''Return'') AND [Quantity] > 0) OR ([Type] = ''Sale'' AND [Quantity] < 0) OR ([Type] = ''Adjust'' AND [Quantity] <> 0)) AND (([Type] IN (''Receive'',''Adjust'') AND [OrderDetailId] IS NULL) OR ([Type] IN (''Sale'',''Return'') AND [OrderDetailId] IS NOT NULL AND [OrderId] IS NOT NULL)))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'ALTER TABLE [InventoryTransactions] ADD CONSTRAINT [CK_InventoryTransactions_Values] CHECK ([Before] >= 0 AND [After] >= 0 AND CAST([Before] AS bigint) + [Quantity] = [After])');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    CREATE UNIQUE INDEX [IX_InvoiceIssueRequests_InvoiceId] ON [InvoiceIssueRequests] ([InvoiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    CREATE INDEX [IX_PromotionUsages_CustomerId] ON [PromotionUsages] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PromotionUsages_OrderId] ON [PromotionUsages] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_PromotionUsages_PromotionId_CustomerId] ON [PromotionUsages] ([PromotionId], [CustomerId]) WHERE [ReleasedAt] IS NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    CREATE INDEX [IX_RefundAttempts_PaymentId] ON [RefundAttempts] ([PaymentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_RefundAttempts_ProviderAppId_GatewayRefundId] ON [RefundAttempts] ([ProviderAppId], [GatewayRefundId]) WHERE [GatewayRefundId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RefundAttempts_ProviderAppId_MerchantRefundId] ON [RefundAttempts] ([ProviderAppId], [MerchantRefundId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [InventoryTransactions] ADD CONSTRAINT [FK_InventoryTransactions_OrderDetails_OrderDetailId] FOREIGN KEY ([OrderDetailId]) REFERENCES [OrderDetails] ([OrderDetailId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [InvoiceDetails] ADD CONSTRAINT [FK_InvoiceDetails_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([InvoiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [InvoiceDetails] ADD CONSTRAINT [FK_InvoiceDetails_OrderDetails_OrderDetailId] FOREIGN KEY ([OrderDetailId]) REFERENCES [OrderDetails] ([OrderDetailId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [InvoiceDetails] ADD CONSTRAINT [FK_InvoiceDetails_SessionCharges_SessionChargeId] FOREIGN KEY ([SessionChargeId]) REFERENCES [SessionCharges] ([ChargeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [OrderDetails] ADD CONSTRAINT [FK_OrderDetails_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD CONSTRAINT [FK_Payments_Invoices_InvoiceId] FOREIGN KEY ([InvoiceId]) REFERENCES [Invoices] ([InvoiceId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD CONSTRAINT [FK_Payments_OrderDetails_OrderDetailId] FOREIGN KEY ([OrderDetailId]) REFERENCES [OrderDetails] ([OrderDetailId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD CONSTRAINT [FK_Payments_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD CONSTRAINT [FK_Payments_Payments_RefundOfPaymentId] FOREIGN KEY ([RefundOfPaymentId]) REFERENCES [Payments] ([PaymentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD CONSTRAINT [FK_Payments_SessionCharges_SessionChargeId] FOREIGN KEY ([SessionChargeId]) REFERENCES [SessionCharges] ([ChargeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    ALTER TABLE [Payments] ADD CONSTRAINT [FK_Payments_WalletTransactions_WalletTransactionId] FOREIGN KEY ([WalletTransactionId]) REFERENCES [WalletTransactions] ([TransactionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261107071954_IntegrateInventoryInvoiceVoucherContracts'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261107071954_IntegrateInventoryInvoiceVoucherContracts', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114071953_AddInventoryMovementOperationKey'
)
BEGIN
    ALTER TABLE [InventoryTransactions] ADD [OperationKey] nvarchar(200) COLLATE Latin1_General_100_BIN2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114071953_AddInventoryMovementOperationKey'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_InventoryTransactions_OperationKey] ON [InventoryTransactions] ([OperationKey]) WHERE [OperationKey] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114071953_AddInventoryMovementOperationKey'
)
BEGIN
    EXEC(N'ALTER TABLE [InventoryTransactions] ADD CONSTRAINT [CK_InventoryTransactions_OperationKey] CHECK ([OperationKey] IS NULL OR LEN(LTRIM(RTRIM([OperationKey]))) > 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114071953_AddInventoryMovementOperationKey'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114071953_AddInventoryMovementOperationKey', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    SET ANSI_WARNINGS ON;
    SET ANSI_NULLS ON;
    SET QUOTED_IDENTIFIER ON;
    SET ANSI_PADDING ON;
    SET CONCAT_NULL_YIELDS_NULL ON;
    SET ARITHABORT ON;
    SET NUMERIC_ROUNDABORT OFF;
    IF EXISTS (SELECT 1 FROM [GamingSessions] WHERE [Status] = N'Active' OR [EndTime] IS NULL GROUP BY [ComputerId] HAVING COUNT_BIG(*) > 1)
        THROW 51024, 'SCRUM24: duplicate open sessions per computer; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [GamingSessions] WHERE [Status] = N'Active' OR [EndTime] IS NULL GROUP BY [CustomerId] HAVING COUNT_BIG(*) > 1)
        THROW 51024, 'SCRUM24: duplicate open sessions per customer; reconcile before migration.', 1;
    IF EXISTS (SELECT 1 FROM [SessionCharges] GROUP BY [GamingSessionId], [EndTime] HAVING COUNT_BIG(*) > 1)
        THROW 51024, 'SCRUM24: duplicate session charge settlement times; reconcile before migration.', 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    DROP INDEX [IX_SessionCharges_GamingSessionId] ON [SessionCharges];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    DROP INDEX [IX_GamingSessions_ComputerId] ON [GamingSessions];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    DROP INDEX [IX_GamingSessions_CustomerId] ON [GamingSessions];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    ALTER TABLE [SessionCharges] ADD [OperationKey] nvarchar(100) COLLATE Latin1_General_100_BIN2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    ALTER TABLE [SessionCharges] ADD [WalletTransactionId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    ALTER TABLE [GamingSessions] ADD [CloseOperationKey] nvarchar(100) COLLATE Latin1_General_100_BIN2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    ALTER TABLE [GamingSessions] ADD [CloseReason] nvarchar(250) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    ALTER TABLE [GamingSessions] ADD [ClosedByEmployeeId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    ALTER TABLE [GamingSessions] ADD [HourlyRateSnapshot] decimal(18,0) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    ALTER TABLE [GamingSessions] ADD [OpenOperationKey] nvarchar(100) COLLATE Latin1_General_100_BIN2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    ALTER TABLE [GamingSessions] ADD [OpenedByEmployeeId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    EXEC(N'ALTER TABLE [GamingSessions] ADD [OpenSessionSlot] AS CASE WHEN [Status] = N''Active'' OR [EndTime] IS NULL THEN 0 ELSE [GamingSessionId] END PERSISTED');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    CREATE UNIQUE INDEX [IX_SessionCharges_GamingSessionId_EndTime] ON [SessionCharges] ([GamingSessionId], [EndTime]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_SessionCharges_OperationKey] ON [SessionCharges] ([OperationKey]) WHERE [OperationKey] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_SessionCharges_WalletTransactionId] ON [SessionCharges] ([WalletTransactionId]) WHERE [WalletTransactionId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    EXEC(N'ALTER TABLE [SessionCharges] ADD CONSTRAINT [CK_SessionCharges_BillingMetadata] CHECK ([OperationKey] IS NULL OR (LEN(LTRIM(RTRIM([OperationKey]))) > 0 AND [Amount] > 0 AND [EndTime] > [StartTime]))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    CREATE INDEX [IX_GamingSessions_ClosedByEmployeeId] ON [GamingSessions] ([ClosedByEmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_GamingSessions_CloseOperationKey] ON [GamingSessions] ([CloseOperationKey]) WHERE [CloseOperationKey] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    CREATE INDEX [IX_GamingSessions_OpenedByEmployeeId] ON [GamingSessions] ([OpenedByEmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_GamingSessions_OpenOperationKey] ON [GamingSessions] ([OpenOperationKey]) WHERE [OpenOperationKey] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    CREATE UNIQUE INDEX [UX_GamingSessions_OpenComputer] ON [GamingSessions] ([ComputerId], [OpenSessionSlot]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    CREATE UNIQUE INDEX [UX_GamingSessions_OpenCustomer] ON [GamingSessions] ([CustomerId], [OpenSessionSlot]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    EXEC(N'ALTER TABLE [GamingSessions] ADD CONSTRAINT [CK_GamingSessions_OperationKeys] CHECK (([OpenOperationKey] IS NULL OR LEN(LTRIM(RTRIM([OpenOperationKey]))) > 0) AND ([CloseOperationKey] IS NULL OR LEN(LTRIM(RTRIM([CloseOperationKey]))) > 0))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    EXEC(N'ALTER TABLE [GamingSessions] ADD CONSTRAINT [CK_GamingSessions_RateSnapshot] CHECK ([HourlyRateSnapshot] IS NULL OR [HourlyRateSnapshot] > 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    ALTER TABLE [GamingSessions] ADD CONSTRAINT [FK_GamingSessions_Employees_ClosedByEmployeeId] FOREIGN KEY ([ClosedByEmployeeId]) REFERENCES [Employees] ([EmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    ALTER TABLE [GamingSessions] ADD CONSTRAINT [FK_GamingSessions_Employees_OpenedByEmployeeId] FOREIGN KEY ([OpenedByEmployeeId]) REFERENCES [Employees] ([EmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    ALTER TABLE [SessionCharges] ADD CONSTRAINT [FK_SessionCharges_WalletTransactions_WalletTransactionId] FOREIGN KEY ([WalletTransactionId]) REFERENCES [WalletTransactions] ([TransactionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114104346_PrepareSessionBilling'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114104346_PrepareSessionBilling', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    DECLARE @var31 nvarchar(max);
    SELECT @var31 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[WalletTransactions]') AND [c].[name] = N'Type');
    IF @var31 IS NOT NULL EXEC(N'ALTER TABLE [WalletTransactions] DROP CONSTRAINT ' + @var31 + ';');
    ALTER TABLE [WalletTransactions] ALTER COLUMN [Type] nvarchar(50) COLLATE Latin1_General_100_BIN2 NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    ALTER TABLE [WalletTransactions] ADD [ActorEmployeeId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    ALTER TABLE [WalletTransactions] ADD [ActorType] nvarchar(10) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    ALTER TABLE [WalletTransactions] ADD [Kind] nvarchar(10) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    ALTER TABLE [WalletTransactions] ADD [OperationKey] nvarchar(100) COLLATE Latin1_General_100_BIN2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    ALTER TABLE [WalletTransactions] ADD [OriginalDebitId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    ALTER TABLE [WalletTransactions] ADD [SourceId] nvarchar(100) COLLATE Latin1_General_100_BIN2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    ALTER TABLE [WalletTransactions] ADD [SourceType] nvarchar(50) COLLATE Latin1_General_100_BIN2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    CREATE TABLE [CounterTopUpRequests] (
        [RequestId] int NOT NULL IDENTITY,
        [CustomerId] int NOT NULL,
        [RequestKey] uniqueidentifier NOT NULL,
        [Amount] decimal(18,0) NOT NULL,
        [Status] nvarchar(20) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [ApprovedAt] datetime2 NULL,
        [ApprovedByEmployeeId] int NULL,
        [CashAmountReceived] decimal(18,0) NULL,
        [WalletTransactionId] int NULL,
        CONSTRAINT [PK_CounterTopUpRequests] PRIMARY KEY ([RequestId]),
        CONSTRAINT [CK_CounterTopUpRequests_Amount] CHECK ([Amount] IN (10000,20000,30000,50000,100000,200000,300000,500000)),
        CONSTRAINT [CK_CounterTopUpRequests_State] CHECK (([Status] = N'Pending' AND [ApprovedAt] IS NULL AND [ApprovedByEmployeeId] IS NULL AND [CashAmountReceived] IS NULL AND [WalletTransactionId] IS NULL) OR ([Status] = N'Approved' AND [ApprovedAt] IS NOT NULL AND [ApprovedAt] >= [CreatedAt] AND [ApprovedByEmployeeId] IS NOT NULL AND [CashAmountReceived] IS NOT NULL AND [CashAmountReceived] = [Amount] AND [WalletTransactionId] IS NOT NULL)),
        CONSTRAINT [FK_CounterTopUpRequests_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([CustomerId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CounterTopUpRequests_Employees_ApprovedByEmployeeId] FOREIGN KEY ([ApprovedByEmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_CounterTopUpRequests_WalletTransactions_WalletTransactionId] FOREIGN KEY ([WalletTransactionId]) REFERENCES [WalletTransactions] ([TransactionId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    CREATE INDEX [IX_WalletTransactions_ActorEmployeeId] ON [WalletTransactions] ([ActorEmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_WalletTransactions_OperationKey] ON [WalletTransactions] ([OperationKey]) WHERE [OperationKey] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    CREATE INDEX [IX_WalletTransactions_OriginalDebitId] ON [WalletTransactions] ([OriginalDebitId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_WalletTransactions_SourceType_SourceId_Type] ON [WalletTransactions] ([SourceType], [SourceId], [Type]) WHERE [SourceType] IS NOT NULL AND [SourceId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    EXEC(N'ALTER TABLE [WalletTransactions] ADD CONSTRAINT [CK_WalletTransactions_WriterMetadata] CHECK (([OperationKey] IS NULL AND [Kind] IS NULL AND [SourceType] IS NULL AND [SourceId] IS NULL AND [OriginalDebitId] IS NULL AND [ActorType] IS NULL AND [ActorEmployeeId] IS NULL) OR ([OperationKey] IS NOT NULL AND LEN(LTRIM(RTRIM([OperationKey]))) > 0 AND [Kind] IS NOT NULL AND [Kind] IN (''Credit'',''Debit'',''Refund'') AND [SourceType] IS NOT NULL AND LEN(LTRIM(RTRIM([SourceType]))) > 0 AND [SourceId] IS NOT NULL AND LEN(LTRIM(RTRIM([SourceId]))) > 0 AND [ActorType] IS NOT NULL AND (([ActorType] = ''Staff'' AND [ActorEmployeeId] IS NOT NULL) OR ([ActorType] = ''System'' AND [ActorEmployeeId] IS NULL)) AND [BalanceAfter] >= 0 AND (([Kind] = ''Debit'' AND [Amount] < 0 AND [OriginalDebitId] IS NULL) OR ([Kind] = ''Credit'' AND [Amount] > 0 AND [OriginalDebitId] IS NULL) OR ([Kind] = ''Refund'' AND [Amount] > 0 AND [OriginalDebitId] IS NOT NULL AND [OriginalDebitId] <> [TransactionId]))))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    CREATE INDEX [IX_CounterTopUpRequests_ApprovedByEmployeeId] ON [CounterTopUpRequests] ([ApprovedByEmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CounterTopUpRequests_CustomerId_RequestKey] ON [CounterTopUpRequests] ([CustomerId], [RequestKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_CounterTopUpRequests_WalletTransactionId] ON [CounterTopUpRequests] ([WalletTransactionId]) WHERE [WalletTransactionId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UX_CounterTopUpRequests_PendingCustomer] ON [CounterTopUpRequests] ([CustomerId]) WHERE [Status] = N''Pending''');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    ALTER TABLE [WalletTransactions] ADD CONSTRAINT [FK_WalletTransactions_Employees_ActorEmployeeId] FOREIGN KEY ([ActorEmployeeId]) REFERENCES [Employees] ([EmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    ALTER TABLE [WalletTransactions] ADD CONSTRAINT [FK_WalletTransactions_WalletTransactions_OriginalDebitId] FOREIGN KEY ([OriginalDebitId]) REFERENCES [WalletTransactions] ([TransactionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112809_WalletLedgerCounterTopUps'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114112809_WalletLedgerCounterTopUps', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112818_CounterTopUpBonuses'
)
BEGIN
    ALTER TABLE [CounterTopUpRequests] ADD [BonusAmount] decimal(18,0) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112818_CounterTopUpBonuses'
)
BEGIN
    ALTER TABLE [CounterTopUpRequests] ADD [TotalAmount] decimal(18,0) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112818_CounterTopUpBonuses'
)
BEGIN
    EXEC(N'UPDATE [CounterTopUpRequests]
    SET [BonusAmount] = CASE WHEN [Status] = N''Pending'' THEN
        CASE [Amount] WHEN 50000 THEN 5000 WHEN 100000 THEN 15000
            WHEN 200000 THEN 35000 WHEN 300000 THEN 50000 WHEN 500000 THEN 100000 ELSE 0 END
        ELSE 0 END;
    UPDATE [CounterTopUpRequests] SET [TotalAmount] = [Amount] + [BonusAmount];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112818_CounterTopUpBonuses'
)
BEGIN
    EXEC(N'ALTER TABLE [CounterTopUpRequests] ADD CONSTRAINT [CK_CounterTopUpRequests_Bonus] CHECK ([BonusAmount] >= 0 AND [TotalAmount] = [Amount] + [BonusAmount])');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114112818_CounterTopUpBonuses'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114112818_CounterTopUpBonuses', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114115920_AddTournamentRegistrationRiotId'
)
BEGIN
    ALTER TABLE [TournamentRegistrations] ADD [RiotId] nvarchar(128) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261114115920_AddTournamentRegistrationRiotId'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261114115920_AddTournamentRegistrationRiotId', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115041906_AddTournamentConcurrencyAndCreateIdempotency'
)
BEGIN
    DROP INDEX [IX_Tournaments_CreatedBy] ON [Tournaments];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115041906_AddTournamentConcurrencyAndCreateIdempotency'
)
BEGIN
    ALTER TABLE [Tournaments] ADD [CreateRequestFingerprint] varchar(64) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115041906_AddTournamentConcurrencyAndCreateIdempotency'
)
BEGIN
    ALTER TABLE [Tournaments] ADD [CreateRequestKey] nvarchar(100) COLLATE Latin1_General_100_BIN2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115041906_AddTournamentConcurrencyAndCreateIdempotency'
)
BEGIN
    ALTER TABLE [Tournaments] ADD [Version] rowversion NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115041906_AddTournamentConcurrencyAndCreateIdempotency'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Tournaments_CreatedBy_CreateRequestKey] ON [Tournaments] ([CreatedBy], [CreateRequestKey]) WHERE [CreateRequestKey] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115041906_AddTournamentConcurrencyAndCreateIdempotency'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261115041906_AddTournamentConcurrencyAndCreateIdempotency', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115113051_AddTournamentWalletSettlement'
)
BEGIN
    ALTER TABLE [TournamentRegistrations] ADD [ChargeTransactionId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115113051_AddTournamentWalletSettlement'
)
BEGIN
    ALTER TABLE [TournamentRegistrations] ADD [FeeCharged] decimal(18,0) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115113051_AddTournamentWalletSettlement'
)
BEGIN
    ALTER TABLE [GamingSessions] ADD [PricePerHourSnapshot] decimal(18,0) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115113051_AddTournamentWalletSettlement'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_TournamentRegistrations_ChargeTransactionId] ON [TournamentRegistrations] ([ChargeTransactionId]) WHERE [ChargeTransactionId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115113051_AddTournamentWalletSettlement'
)
BEGIN
    ALTER TABLE [TournamentRegistrations] ADD CONSTRAINT [FK_TournamentRegistrations_WalletTransactions_ChargeTransactionId] FOREIGN KEY ([ChargeTransactionId]) REFERENCES [WalletTransactions] ([TransactionId]) ON DELETE NO ACTION;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115113051_AddTournamentWalletSettlement'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261115113051_AddTournamentWalletSettlement', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115115310_AddTournamentTransitionIdempotency'
)
BEGIN
    CREATE TABLE [TournamentTransitions] (
        [TournamentTransitionId] int NOT NULL IDENTITY,
        [TournamentId] int NOT NULL,
        [EmployeeId] int NOT NULL,
        [RequestKey] nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [ToStatus] nvarchar(50) NOT NULL,
        [ExpectedVersion] nvarchar(12) NOT NULL,
        [ResponseJson] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_TournamentTransitions] PRIMARY KEY ([TournamentTransitionId]),
        CONSTRAINT [FK_TournamentTransitions_Employees_EmployeeId] FOREIGN KEY ([EmployeeId]) REFERENCES [Employees] ([EmployeeId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_TournamentTransitions_Tournaments_TournamentId] FOREIGN KEY ([TournamentId]) REFERENCES [Tournaments] ([TournamentId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115115310_AddTournamentTransitionIdempotency'
)
BEGIN
    CREATE INDEX [IX_TournamentTransitions_EmployeeId] ON [TournamentTransitions] ([EmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115115310_AddTournamentTransitionIdempotency'
)
BEGIN
    CREATE UNIQUE INDEX [IX_TournamentTransitions_TournamentId_EmployeeId_RequestKey] ON [TournamentTransitions] ([TournamentId], [EmployeeId], [RequestKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115115310_AddTournamentTransitionIdempotency'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261115115310_AddTournamentTransitionIdempotency', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115142815_AddInvoiceIssuingSnapshots'
)
BEGIN
    DECLARE @var32 nvarchar(max);
    SELECT @var32 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Invoices]') AND [c].[name] = N'EmployeeId');
    IF @var32 IS NOT NULL EXEC(N'ALTER TABLE [Invoices] DROP CONSTRAINT ' + @var32 + ';');
    ALTER TABLE [Invoices] ALTER COLUMN [EmployeeId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115142815_AddInvoiceIssuingSnapshots'
)
BEGIN
    ALTER TABLE [Invoices] ADD [ActorType] nvarchar(10) NOT NULL DEFAULT N'Staff';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115142815_AddInvoiceIssuingSnapshots'
)
BEGIN
    ALTER TABLE [InvoiceDetails] ADD [CancelledAmount] decimal(18,0) NOT NULL DEFAULT 0.0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115142815_AddInvoiceIssuingSnapshots'
)
BEGIN
    ALTER TABLE [InvoiceDetails] ADD [VoucherCodeSnapshot] nvarchar(50) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115142815_AddInvoiceIssuingSnapshots'
)
BEGIN
    ALTER TABLE [InvoiceDetails] ADD [VoucherDiscountTypeSnapshot] nvarchar(10) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115142815_AddInvoiceIssuingSnapshots'
)
BEGIN
    ALTER TABLE [InvoiceDetails] ADD [VoucherDiscountValueSnapshot] decimal(18,2) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115142815_AddInvoiceIssuingSnapshots'
)
BEGIN
    EXEC(N'ALTER TABLE [Invoices] ADD CONSTRAINT [CK_Invoices_Actor] CHECK (([ActorType] = ''Staff'' AND [EmployeeId] IS NOT NULL) OR ([ActorType] = ''System'' AND [EmployeeId] IS NULL AND [GamingSessionId] IS NOT NULL))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115142815_AddInvoiceIssuingSnapshots'
)
BEGIN
    EXEC(N'ALTER TABLE [InvoiceDetails] ADD CONSTRAINT [CK_InvoiceDetails_Cancelled] CHECK ([CancelledAmount] >= 0 AND [CancelledAmount] <= [Amount])');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115142815_AddInvoiceIssuingSnapshots'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261115142815_AddInvoiceIssuingSnapshots', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115145716_TrackOrderDetailCancellation'
)
BEGIN
    ALTER TABLE [OrderDetails] ADD [Status] nvarchar(30) NOT NULL DEFAULT N'Pending';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115145716_TrackOrderDetailCancellation'
)
BEGIN
    EXEC(N'ALTER TABLE [OrderDetails] ADD CONSTRAINT [CK_OrderDetails_Status] CHECK ([Status] IN (''Pending'',''Confirmed'',''Cancelled''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115145716_TrackOrderDetailCancellation'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261115145716_TrackOrderDetailCancellation', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115162202_ZaloPayGatewayIntents'
)
BEGIN
    CREATE TABLE [ZaloPayIntents] (
        [IntentId] int NOT NULL IDENTITY,
        [CustomerId] int NOT NULL,
        [OrderId] int NULL,
        [Purpose] nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [OperationKey] nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [ExpectedAmountVnd] decimal(18,0) NOT NULL,
        [ProviderAppId] int NOT NULL,
        [MerchantTransactionId] nvarchar(40) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [Status] nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [PaymentUrl] nvarchar(2048) NULL,
        [CreatedAtUtc] datetimeoffset NOT NULL,
        [ExpiresAtUtc] datetimeoffset NOT NULL,
        [ProviderTransactionId] nvarchar(19) COLLATE Latin1_General_100_BIN2 NULL,
        [ProviderAmountVnd] decimal(18,0) NULL,
        [ProviderOccurredAtUtc] datetimeoffset NULL,
        [VerifiedAtUtc] datetimeoffset NULL,
        [RequiresReconciliation] bit NOT NULL,
        [FailureReason] nvarchar(80) NULL,
        [QueryLeaseToken] uniqueidentifier NULL,
        [QueryLeaseUntilUtc] datetimeoffset NULL,
        [NextQueryAtUtc] datetimeoffset NULL,
        [LastQueryAtUtc] datetimeoffset NULL,
        CONSTRAINT [PK_ZaloPayIntents] PRIMARY KEY ([IntentId]),
        CONSTRAINT [CK_ZaloPayIntents_ConfirmedAmount] CHECK ([Status] <> N'Succeeded' OR ([ProviderAmountVnd] IS NOT NULL AND [ProviderAmountVnd] = [ExpectedAmountVnd])),
        CONSTRAINT [CK_ZaloPayIntents_MerchantId] CHECK (LEN([MerchantTransactionId]) = 39 AND SUBSTRING([MerchantTransactionId],1,6) NOT LIKE '%[^0-9]%' AND SUBSTRING([MerchantTransactionId],7,1) = '_' AND SUBSTRING([MerchantTransactionId],8,32) NOT LIKE '%[^0-9a-f]%'),
        CONSTRAINT [CK_ZaloPayIntents_QueryLease] CHECK (([QueryLeaseToken] IS NULL AND [QueryLeaseUntilUtc] IS NULL) OR ([QueryLeaseToken] IS NOT NULL AND [QueryLeaseUntilUtc] IS NOT NULL)),
        CONSTRAINT [CK_ZaloPayIntents_Receipt] CHECK (([ProviderTransactionId] IS NULL AND [ProviderAmountVnd] IS NULL AND [ProviderOccurredAtUtc] IS NULL AND [VerifiedAtUtc] IS NULL AND [Status] <> N'Succeeded') OR ([ProviderTransactionId] IS NOT NULL AND TRY_CONVERT(bigint,[ProviderTransactionId]) IS NOT NULL AND TRY_CONVERT(bigint,[ProviderTransactionId]) > 0 AND CONVERT(varchar(19),TRY_CONVERT(bigint,[ProviderTransactionId])) = [ProviderTransactionId] AND [ProviderTransactionId] NOT LIKE '%[^0-9]%' AND [ProviderAmountVnd] IS NOT NULL AND [ProviderAmountVnd] > 0 AND [VerifiedAtUtc] IS NOT NULL AND ([Status] = N'Succeeded' OR [RequiresReconciliation] = 1))),
        CONSTRAINT [CK_ZaloPayIntents_Source] CHECK (([Purpose] = N'TopUp' AND [OrderId] IS NULL) OR ([Purpose] = N'Order' AND [OrderId] IS NOT NULL)),
        CONSTRAINT [CK_ZaloPayIntents_Values] CHECK ([CustomerId] > 0 AND [ProviderAppId] > 0 AND [ExpectedAmountVnd] BETWEEN 1 AND 999999999 AND [Status] IN (N'Pending',N'Succeeded',N'Failed',N'Expired') AND LEN([OperationKey]) > 0 AND [ExpiresAtUtc] > [CreatedAtUtc]),
        CONSTRAINT [FK_ZaloPayIntents_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([CustomerId]) ON DELETE NO ACTION,
        CONSTRAINT [FK_ZaloPayIntents_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([OrderId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115162202_ZaloPayGatewayIntents'
)
BEGIN
    CREATE INDEX [IX_ZaloPayIntents_CustomerId] ON [ZaloPayIntents] ([CustomerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115162202_ZaloPayGatewayIntents'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ZaloPayIntents_MerchantTransactionId] ON [ZaloPayIntents] ([MerchantTransactionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115162202_ZaloPayGatewayIntents'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ZaloPayIntents_OperationKey] ON [ZaloPayIntents] ([OperationKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115162202_ZaloPayGatewayIntents'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_ZaloPayIntents_OrderId] ON [ZaloPayIntents] ([OrderId]) WHERE [OrderId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115162202_ZaloPayGatewayIntents'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_ZaloPayIntents_ProviderAppId_ProviderTransactionId] ON [ZaloPayIntents] ([ProviderAppId], [ProviderTransactionId]) WHERE [ProviderTransactionId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115162202_ZaloPayGatewayIntents'
)
BEGIN
    CREATE INDEX [IX_ZaloPayIntents_Status_NextQueryAtUtc] ON [ZaloPayIntents] ([Status], [NextQueryAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261115162202_ZaloPayGatewayIntents'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261115162202_ZaloPayGatewayIntents', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117130111_AddProductImageUrl'
)
BEGIN
    ALTER TABLE [Products] ADD [ImageUrl] nvarchar(500) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261117130111_AddProductImageUrl'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261117130111_AddProductImageUrl', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118090000_ComputerSessionsBilling'
)
BEGIN
    IF EXISTS (SELECT ComputerId FROM ComputerMaintenance WHERE EndTime IS NULL GROUP BY ComputerId HAVING COUNT(*) > 1)
        THROW 51000, 'Reconcile duplicate open maintenance records before migration.', 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118090000_ComputerSessionsBilling'
)
BEGIN
    ALTER TABLE [GamingSessions] ADD [ClosedByActorType] nvarchar(20) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118090000_ComputerSessionsBilling'
)
BEGIN
    ALTER TABLE [GamingSessions] ADD [ClosingInvoiceId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118090000_ComputerSessionsBilling'
)
BEGIN
    DROP INDEX [IX_ComputerMaintenance_ComputerId] ON [ComputerMaintenance];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118090000_ComputerSessionsBilling'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_ComputerMaintenance_ComputerId] ON [ComputerMaintenance] ([ComputerId]) WHERE [EndTime] IS NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118090000_ComputerSessionsBilling'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261118090000_ComputerSessionsBilling', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118094500_RegistrationStatsSnapshots'
)
BEGIN
    CREATE TABLE [RegistrationStatsSnapshots] (
        [SnapshotId] uniqueidentifier NOT NULL,
        [RegistrationId] int NOT NULL,
        [RiotId] nvarchar(128) NOT NULL,
        [FetchedAt] datetimeoffset NOT NULL,
        [CanonicalJson] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_RegistrationStatsSnapshots] PRIMARY KEY ([SnapshotId]),
        CONSTRAINT [FK_RegistrationStatsSnapshots_TournamentRegistrations_RegistrationId] FOREIGN KEY ([RegistrationId]) REFERENCES [TournamentRegistrations] ([RegistrationId]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118094500_RegistrationStatsSnapshots'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RegistrationStatsSnapshots_RegistrationId_RiotId_FetchedAt] ON [RegistrationStatsSnapshots] ([RegistrationId], [RiotId], [FetchedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261118094500_RegistrationStatsSnapshots'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261118094500_RegistrationStatsSnapshots', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    ALTER TABLE [WalletTransactions] DROP CONSTRAINT [CK_WalletTransactions_WriterMetadata];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    DECLARE @var33 nvarchar(max);
    SELECT @var33 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[OrderStatusHistory]') AND [c].[name] = N'ChangedBy');
    IF @var33 IS NOT NULL EXEC(N'ALTER TABLE [OrderStatusHistory] DROP CONSTRAINT ' + @var33 + ';');
    ALTER TABLE [OrderStatusHistory] ALTER COLUMN [ChangedBy] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    ALTER TABLE [OrderStatusHistory] ADD [ActorType] nvarchar(10) NOT NULL DEFAULT N'Staff';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    ALTER TABLE [OrderStatusHistory] ADD [OrderDetailId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    ALTER TABLE [OrderStatusHistory] ADD [Reason] nvarchar(250) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    DECLARE @var34 nvarchar(max);
    SELECT @var34 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Orders]') AND [c].[name] = N'EmployeeId');
    IF @var34 IS NOT NULL EXEC(N'ALTER TABLE [Orders] DROP CONSTRAINT ' + @var34 + ';');
    ALTER TABLE [Orders] ALTER COLUMN [EmployeeId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    ALTER TABLE [Orders] ADD [ActorType] nvarchar(10) NOT NULL DEFAULT N'Staff';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    ALTER TABLE [Orders] ADD [LastChangedAtUtc] datetime2 NOT NULL DEFAULT '0001-01-01T00:00:00.0000000';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    ALTER TABLE [Orders] ADD [PaymentMethod] nvarchar(10) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    ALTER TABLE [Orders] ADD [Version] rowversion NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    ALTER TABLE [OrderDetails] ADD [ConfirmedAtUtc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    ALTER TABLE [OrderDetails] ADD [ConfirmedByEmployeeId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    ALTER TABLE [OrderDetails] ADD [LineNumber] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    EXEC(N'UPDATE [Orders] SET [LastChangedAtUtc] = [OrderTime]; WITH numbered AS (SELECT [OrderDetailId], ROW_NUMBER() OVER (PARTITION BY [OrderId] ORDER BY [OrderDetailId]) AS n FROM [OrderDetails]) UPDATE d SET [LineNumber] = n.n FROM [OrderDetails] d JOIN numbered n ON n.[OrderDetailId] = d.[OrderDetailId];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    CREATE TABLE [OrderOperations] (
        [Id] int NOT NULL IDENTITY,
        [ActorType] nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [ActorId] int NOT NULL,
        [Route] nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [Key] nvarchar(100) COLLATE Latin1_General_100_BIN2 NOT NULL,
        [RequestHash] nchar(64) NOT NULL,
        [OrderId] int NOT NULL,
        [CreatedAtUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_OrderOperations] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_OrderOperations_Actor] CHECK ([ActorType] IN ('Staff','Customer') AND [ActorId] > 0),
        CONSTRAINT [FK_OrderOperations_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([OrderId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    EXEC(N'ALTER TABLE [WalletTransactions] ADD CONSTRAINT [CK_WalletTransactions_WriterMetadata] CHECK (([OperationKey] IS NULL AND [Kind] IS NULL AND [SourceType] IS NULL AND [SourceId] IS NULL AND [OriginalDebitId] IS NULL AND [ActorType] IS NULL AND [ActorEmployeeId] IS NULL) OR ([OperationKey] IS NOT NULL AND LEN(LTRIM(RTRIM([OperationKey]))) > 0 AND [Kind] IS NOT NULL AND [Kind] IN (''Credit'',''Debit'',''Refund'') AND [SourceType] IS NOT NULL AND LEN(LTRIM(RTRIM([SourceType]))) > 0 AND [SourceId] IS NOT NULL AND LEN(LTRIM(RTRIM([SourceId]))) > 0 AND [ActorType] IS NOT NULL AND (([ActorType] = ''Staff'' AND [ActorEmployeeId] IS NOT NULL) OR ([ActorType] = ''System'' AND [ActorEmployeeId] IS NULL) OR ([ActorType] = ''Customer'' AND [ActorEmployeeId] IS NULL AND [Kind] = ''Debit'' AND [Type] = ''OrderPayment'' AND [SourceType] = ''Order'')) AND [BalanceAfter] >= 0 AND (([Kind] = ''Debit'' AND [Amount] < 0 AND [OriginalDebitId] IS NULL) OR ([Kind] = ''Credit'' AND [Amount] > 0 AND [OriginalDebitId] IS NULL) OR ([Kind] = ''Refund'' AND [Amount] > 0 AND [OriginalDebitId] IS NOT NULL AND [OriginalDebitId] <> [TransactionId]))))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    CREATE INDEX [IX_OrderStatusHistory_OrderDetailId] ON [OrderStatusHistory] ([OrderDetailId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    EXEC(N'ALTER TABLE [Orders] ADD CONSTRAINT [CK_Orders_Actor] CHECK (([ActorType] = ''Staff'' AND [EmployeeId] IS NOT NULL) OR ([ActorType] = ''Customer'' AND [EmployeeId] IS NULL))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    EXEC(N'ALTER TABLE [Orders] ADD CONSTRAINT [CK_Orders_CheckoutMethod] CHECK ([PaymentMethod] IS NULL OR [PaymentMethod] IN (''Wallet'',''Cash'',''ZaloPay''))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    CREATE INDEX [IX_OrderDetails_ConfirmedByEmployeeId] ON [OrderDetails] ([ConfirmedByEmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    CREATE UNIQUE INDEX [IX_OrderOperations_ActorType_ActorId_Route_Key] ON [OrderOperations] ([ActorType], [ActorId], [Route], [Key]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    CREATE INDEX [IX_OrderOperations_OrderId] ON [OrderOperations] ([OrderId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    ALTER TABLE [OrderDetails] ADD CONSTRAINT [FK_OrderDetails_Employees_ConfirmedByEmployeeId] FOREIGN KEY ([ConfirmedByEmployeeId]) REFERENCES [Employees] ([EmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    ALTER TABLE [OrderStatusHistory] ADD CONSTRAINT [FK_OrderStatusHistory_OrderDetails_OrderDetailId] FOREIGN KEY ([OrderDetailId]) REFERENCES [OrderDetails] ([OrderDetailId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119050701_ImplementFoodOrderCheckout'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119050701_ImplementFoodOrderCheckout', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120081752_AddZaloPayOrderReservations'
)
BEGIN
    ALTER TABLE [Payments] ADD [ApprovedAtUtc] datetimeoffset NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120081752_AddZaloPayOrderReservations'
)
BEGIN
    ALTER TABLE [Payments] ADD [ApprovedByEmployeeId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120081752_AddZaloPayOrderReservations'
)
BEGIN
    ALTER TABLE [Orders] ADD [ReservedUntilUtc] datetimeoffset NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120081752_AddZaloPayOrderReservations'
)
BEGIN
    CREATE INDEX [IX_Payments_ApprovedByEmployeeId] ON [Payments] ([ApprovedByEmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120081752_AddZaloPayOrderReservations'
)
BEGIN
    CREATE INDEX [IX_Orders_Status_ReservedUntilUtc] ON [Orders] ([Status], [ReservedUntilUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120081752_AddZaloPayOrderReservations'
)
BEGIN
    ALTER TABLE [Payments] ADD CONSTRAINT [FK_Payments_Employees_ApprovedByEmployeeId] FOREIGN KEY ([ApprovedByEmployeeId]) REFERENCES [Employees] ([EmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261120081752_AddZaloPayOrderReservations'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261120081752_AddZaloPayOrderReservations', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    ALTER TABLE [ZaloPayIntents] ADD [AppliedAtUtc] datetimeoffset NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    ALTER TABLE [ZaloPayIntents] ADD [PaymentId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    ALTER TABLE [ZaloPayIntents] ADD [SettlementFailureReason] nvarchar(80) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    ALTER TABLE [ZaloPayIntents] ADD [WalletTransactionId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    ALTER TABLE [Payments] ADD [GatewayReservationExpiresAtUtc] datetimeoffset NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    ALTER TABLE [Payments] ADD [ZaloPayIntentId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_ZaloPayIntents_PaymentId] ON [ZaloPayIntents] ([PaymentId]) WHERE [PaymentId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    CREATE INDEX [IX_ZaloPayIntents_Status_AppliedAtUtc] ON [ZaloPayIntents] ([Status], [AppliedAtUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_ZaloPayIntents_WalletTransactionId] ON [ZaloPayIntents] ([WalletTransactionId]) WHERE [WalletTransactionId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    EXEC(N'ALTER TABLE [ZaloPayIntents] ADD CONSTRAINT [CK_ZaloPayIntents_Applied] CHECK (([AppliedAtUtc] IS NULL AND [WalletTransactionId] IS NULL AND [PaymentId] IS NULL) OR ([AppliedAtUtc] IS NOT NULL AND [VerifiedAtUtc] IS NOT NULL AND [AppliedAtUtc] >= [VerifiedAtUtc] AND [Status] = N''Succeeded'' AND [ProviderAmountVnd] IS NOT NULL AND [ProviderAmountVnd] = [ExpectedAmountVnd] AND (([Purpose] = N''TopUp'' AND [WalletTransactionId] IS NOT NULL AND [PaymentId] IS NULL) OR ([Purpose] = N''Order'' AND [PaymentId] IS NOT NULL AND [WalletTransactionId] IS NULL))))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Payments_ZaloPayIntentId] ON [Payments] ([ZaloPayIntentId]) WHERE [ZaloPayIntentId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    EXEC(N'ALTER TABLE [Payments] ADD CONSTRAINT [CK_Payments_ZaloPayIntent] CHECK (([ZaloPayIntentId] IS NULL AND [GatewayReservationExpiresAtUtc] IS NULL) OR ([ZaloPayIntentId] IS NOT NULL AND [GatewayReservationExpiresAtUtc] IS NOT NULL AND [Method] = ''ZaloPay'' AND [Type] = ''Payment'' AND [OrderId] IS NOT NULL AND [SessionChargeId] IS NULL))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    ALTER TABLE [Payments] ADD CONSTRAINT [FK_Payments_ZaloPayIntents_ZaloPayIntentId] FOREIGN KEY ([ZaloPayIntentId]) REFERENCES [ZaloPayIntents] ([IntentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    ALTER TABLE [ZaloPayIntents] ADD CONSTRAINT [FK_ZaloPayIntents_Payments_PaymentId] FOREIGN KEY ([PaymentId]) REFERENCES [Payments] ([PaymentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    ALTER TABLE [ZaloPayIntents] ADD CONSTRAINT [FK_ZaloPayIntents_WalletTransactions_WalletTransactionId] FOREIGN KEY ([WalletTransactionId]) REFERENCES [WalletTransactions] ([TransactionId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130095249_ZaloPayReceiptSettlement'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130095249_ZaloPayReceiptSettlement', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202103000_AddEmployeeRowVersion'
)
BEGIN
    ALTER TABLE [Employees] ADD [Version] rowversion NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202103000_AddEmployeeRowVersion'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261202103000_AddEmployeeRowVersion', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202103100_AddEmployeeIdempotency'
)
BEGIN
    ALTER TABLE [Employees] ADD [CreateRequestKey] nvarchar(100) COLLATE Latin1_General_100_BIN2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202103100_AddEmployeeIdempotency'
)
BEGIN
    ALTER TABLE [Employees] ADD [CreateRequestFingerprint] varchar(64) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202103100_AddEmployeeIdempotency'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Employees_CreateRequestKey] ON [Employees] ([CreateRequestKey]) WHERE [CreateRequestKey] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202103100_AddEmployeeIdempotency'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261202103100_AddEmployeeIdempotency', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202103200_AddEmployeeMutationIdempotency'
)
BEGIN
    DROP INDEX [IX_AuditLogs_EmployeeId] ON [AuditLogs];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202103200_AddEmployeeMutationIdempotency'
)
BEGIN
    ALTER TABLE [AuditLogs] ADD [RequestFingerprint] varchar(64) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202103200_AddEmployeeMutationIdempotency'
)
BEGIN
    ALTER TABLE [AuditLogs] ADD [RequestKey] nvarchar(100) COLLATE Latin1_General_100_BIN2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202103200_AddEmployeeMutationIdempotency'
)
BEGIN
    ALTER TABLE [AuditLogs] ADD [ResponseJson] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202103200_AddEmployeeMutationIdempotency'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_AuditLogs_EmployeeId_RequestKey] ON [AuditLogs] ([EmployeeId], [RequestKey]) WHERE [RequestKey] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202103200_AddEmployeeMutationIdempotency'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261202103200_AddEmployeeMutationIdempotency', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203090000_ConfirmTournamentTeams'
)
BEGIN
    ALTER TABLE [Tournaments] ADD [PlanSnapshot] nvarchar(max) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203090000_ConfirmTournamentTeams'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261203090000_ConfirmTournamentTeams', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205105243_AddOrderCancellationRequests'
)
BEGIN
    ALTER TABLE [Payments] ADD [ReplacementOfRefundId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205105243_AddOrderCancellationRequests'
)
BEGIN
    ALTER TABLE [OrderDetails] ADD [CancelReason] nvarchar(250) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205105243_AddOrderCancellationRequests'
)
BEGIN
    CREATE TABLE [OrderCancellationRequests] (
        [CancellationRequestId] int NOT NULL IDENTITY,
        [OrderId] int NOT NULL,
        [ActorType] nvarchar(10) NOT NULL,
        [ActorId] int NOT NULL,
        [Status] nvarchar(10) NOT NULL DEFAULT N'Pending',
        [Reason] nvarchar(250) NOT NULL,
        [ResolutionReason] nvarchar(250) NULL,
        [RequestedAtUtc] datetimeoffset NOT NULL,
        [ResolvedAtUtc] datetimeoffset NULL,
        [ResolvedByEmployeeId] int NULL,
        CONSTRAINT [PK_OrderCancellationRequests] PRIMARY KEY ([CancellationRequestId]),
        CONSTRAINT [CK_OrderCancellationRequests_Actor] CHECK ([ActorType] IN ('Staff','Customer') AND [ActorId] > 0),
        CONSTRAINT [CK_OrderCancellationRequests_Reason] CHECK (LEN(LTRIM(RTRIM([Reason]))) > 0),
        CONSTRAINT [CK_OrderCancellationRequests_Status] CHECK ([Status] IN ('Pending','Approved','Rejected')),
        CONSTRAINT [FK_OrderCancellationRequests_Employees_ResolvedByEmployeeId] FOREIGN KEY ([ResolvedByEmployeeId]) REFERENCES [Employees] ([EmployeeId]),
        CONSTRAINT [FK_OrderCancellationRequests_Orders_OrderId] FOREIGN KEY ([OrderId]) REFERENCES [Orders] ([OrderId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205105243_AddOrderCancellationRequests'
)
BEGIN
    CREATE TABLE [OrderCancellationRequestItems] (
        [CancellationRequestItemId] int NOT NULL IDENTITY,
        [CancellationRequestId] int NOT NULL,
        [OrderDetailId] int NOT NULL,
        CONSTRAINT [PK_OrderCancellationRequestItems] PRIMARY KEY ([CancellationRequestItemId]),
        CONSTRAINT [CK_OrderCancellationRequestItems_Values] CHECK ([OrderDetailId] > 0),
        CONSTRAINT [FK_OrderCancellationRequestItems_OrderCancellationRequests_CancellationRequestId] FOREIGN KEY ([CancellationRequestId]) REFERENCES [OrderCancellationRequests] ([CancellationRequestId]) ON DELETE CASCADE,
        CONSTRAINT [FK_OrderCancellationRequestItems_OrderDetails_OrderDetailId] FOREIGN KEY ([OrderDetailId]) REFERENCES [OrderDetails] ([OrderDetailId])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205105243_AddOrderCancellationRequests'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Payments_ReplacementOfRefundId] ON [Payments] ([ReplacementOfRefundId]) WHERE [ReplacementOfRefundId] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205105243_AddOrderCancellationRequests'
)
BEGIN
    EXEC(N'ALTER TABLE [Payments] ADD CONSTRAINT [CK_Payments_Replacement] CHECK ([ReplacementOfRefundId] IS NULL OR ([Type] = ''Refund'' AND [Method] = ''ZaloPay'' AND [ReplacementOfRefundId] <> [PaymentId]))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205105243_AddOrderCancellationRequests'
)
BEGIN
    CREATE UNIQUE INDEX [IX_OrderCancellationRequestItems_CancellationRequestId_OrderDetailId] ON [OrderCancellationRequestItems] ([CancellationRequestId], [OrderDetailId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205105243_AddOrderCancellationRequests'
)
BEGIN
    CREATE INDEX [IX_OrderCancellationRequestItems_OrderDetailId] ON [OrderCancellationRequestItems] ([OrderDetailId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205105243_AddOrderCancellationRequests'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_OrderCancellationRequests_OrderId_Status] ON [OrderCancellationRequests] ([OrderId], [Status]) WHERE [Status] = ''Pending''');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205105243_AddOrderCancellationRequests'
)
BEGIN
    CREATE INDEX [IX_OrderCancellationRequests_ResolvedByEmployeeId] ON [OrderCancellationRequests] ([ResolvedByEmployeeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205105243_AddOrderCancellationRequests'
)
BEGIN
    ALTER TABLE [Payments] ADD CONSTRAINT [FK_Payments_Payments_ReplacementOfRefundId] FOREIGN KEY ([ReplacementOfRefundId]) REFERENCES [Payments] ([PaymentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205105243_AddOrderCancellationRequests'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261205105243_AddOrderCancellationRequests', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205151719_AddTournamentCancellation'
)
BEGIN
    ALTER TABLE [Tournaments] ADD [FullRefundBeforeUtc] datetime2 NOT NULL DEFAULT '0001-01-01T00:00:00.0000000';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205151719_AddTournamentCancellation'
)
BEGIN
    EXEC(N'UPDATE [Tournaments] SET [FullRefundBeforeUtc] = [RegistrationEnd];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205151719_AddTournamentCancellation'
)
BEGIN
    ALTER TABLE [TournamentRegistrations] ADD [CancelReason] nvarchar(250) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205151719_AddTournamentCancellation'
)
BEGIN
    ALTER TABLE [TournamentRegistrations] ADD [CancelledAtUtc] datetime2 NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205151719_AddTournamentCancellation'
)
BEGIN
    ALTER TABLE [TournamentRegistrations] ADD [FeeRefunded] decimal(18,0) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205151719_AddTournamentCancellation'
)
BEGIN
    ALTER TABLE [TournamentRegistrations] ADD [Version] rowversion NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205151719_AddTournamentCancellation'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261205151719_AddTournamentCancellation', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205182443_AddPromotionConcurrencyVersion'
)
BEGIN
    ALTER TABLE [Promotions] ADD [Version] rowversion NOT NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261205182443_AddPromotionConcurrencyVersion'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261205182443_AddPromotionConcurrencyVersion', N'10.0.14');
END;

COMMIT;
GO
