-- Seed dữ liệu demo tái sử dụng cho DB thử (SCRUM-44).
-- CHỈ chạy trên DB thử riêng (CyberManagement_Trial* hoặc CyberManagement_AuthChecks_*),
-- tuyệt đối không chạy trên CyberManagement_Dev hoặc database dùng chung.
-- Idempotent: chạy lặp không tạo bản sao và giữ nguyên thay đổi sau đó.
-- Không tạo hóa đơn/Payment/ledger giả để không làm sai lệch báo cáo doanh thu thực.
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_WARNINGS ON;
SET QUOTED_IDENTIFIER ON;

IF DB_NAME() <> N'CyberManagement_Trial'
   AND DB_NAME() NOT LIKE N'CyberManagement[_]Trial[_]%'
   AND DB_NAME() NOT LIKE N'CyberManagement[_]AuthChecks[_]%'
    THROW 51000, 'DemoTrialSeed.sql chi duoc phep chay tren DB thu rieng (CyberManagement_Trial* hoac CyberManagement_AuthChecks_*), khong chay tren DB chung.', 1;

IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory
               WHERE MigrationId = N'20261205182443_AddPromotionConcurrencyVersion')
    THROW 51000, 'Hay ap du tat ca EF migrations (den AddPromotionConcurrencyVersion) truoc khi chay DemoTrialSeed.sql.', 1;

BEGIN TRY
    BEGIN TRANSACTION;

    -- 1. Phòng máy
    IF NOT EXISTS (SELECT 1 FROM dbo.ComputerRooms WHERE RoomName = N'Phòng Thường')
        INSERT dbo.ComputerRooms (RoomName, Floor, Description)
        VALUES (N'Phòng Thường', 1, N'Khu vực máy tiêu chuẩn demo');

    IF NOT EXISTS (SELECT 1 FROM dbo.ComputerRooms WHERE RoomName = N'Phòng VIP')
        INSERT dbo.ComputerRooms (RoomName, Floor, Description)
        VALUES (N'Phòng VIP', 2, N'Khu vực máy cấu hình cao demo');

    DECLARE @NormalRoomId int = (SELECT TOP 1 RoomId FROM dbo.ComputerRooms WHERE RoomName = N'Phòng Thường' ORDER BY RoomId);
    DECLARE @VipRoomId int = (SELECT TOP 1 RoomId FROM dbo.ComputerRooms WHERE RoomName = N'Phòng VIP' ORDER BY RoomId);

    -- 2. Loại máy
    IF NOT EXISTS (SELECT 1 FROM dbo.ComputerTypes WHERE TypeName = N'Standard')
        INSERT dbo.ComputerTypes (TypeName, PricePerHour, CPU, GPU, RAM, Description)
        VALUES (N'Standard', 10000, N'Intel Core i5-12400F', N'RTX 3060 12GB', N'16GB DDR4', N'Cấu hình tiêu chuẩn demo');

    IF NOT EXISTS (SELECT 1 FROM dbo.ComputerTypes WHERE TypeName = N'VIP')
        INSERT dbo.ComputerTypes (TypeName, PricePerHour, CPU, GPU, RAM, Description)
        VALUES (N'VIP', 20000, N'Intel Core i7-13700F', N'RTX 4070 12GB', N'32GB DDR5', N'Cấu hình VIP demo');

    DECLARE @StandardTypeId int = (SELECT TOP 1 ComputerTypeId FROM dbo.ComputerTypes WHERE TypeName = N'Standard' ORDER BY ComputerTypeId);
    DECLARE @VipTypeId int = (SELECT TOP 1 ComputerTypeId FROM dbo.ComputerTypes WHERE TypeName = N'VIP' ORDER BY ComputerTypeId);

    -- 3. Danh sách máy tính demo (6 máy)
    DECLARE @Computers TABLE (
        RoomId int NOT NULL,
        ComputerTypeId int NOT NULL,
        ComputerName nvarchar(100) NOT NULL
    );
    INSERT @Computers (RoomId, ComputerTypeId, ComputerName) VALUES
        (@NormalRoomId, @StandardTypeId, N'PC-01'),
        (@NormalRoomId, @StandardTypeId, N'PC-02'),
        (@NormalRoomId, @StandardTypeId, N'PC-03'),
        (@NormalRoomId, @StandardTypeId, N'PC-04'),
        (@VipRoomId, @VipTypeId, N'VIP-01'),
        (@VipRoomId, @VipTypeId, N'VIP-02');

    INSERT dbo.Computers (RoomId, ComputerTypeId, ComputerName, Status)
    SELECT c.RoomId, c.ComputerTypeId, c.ComputerName, N'Available'
    FROM @Computers c
    WHERE NOT EXISTS (
        SELECT 1 FROM dbo.Computers existing
        WHERE existing.RoomId = c.RoomId AND existing.ComputerName = c.ComputerName
    );
    DECLARE @AddedComputers int = @@ROWCOUNT;

    -- 4. Nhà cung cấp demo
    IF NOT EXISTS (SELECT 1 FROM dbo.Suppliers WHERE SupplierName = N'Nhà cung cấp NEXORA Demo')
        INSERT dbo.Suppliers (SupplierName, Phone, Email, Address)
        VALUES (N'Nhà cung cấp NEXORA Demo', N'0900000100', N'supplier-demo@nexora.local', N'TP. Hồ Chí Minh');

    -- 5. Voucher món ăn demo (chỉ áp cho đơn món ăn theo policy)
    IF NOT EXISTS (SELECT 1 FROM dbo.Promotions WHERE Code = N'NEXORA10K')
        INSERT dbo.Promotions (Code, PromoName, DiscountType, DiscountValue, MinOrderAmount, MaxDiscountAmount, StartDate, EndDate, TotalUsageLimit, PerCustomerUsageLimit, IsActive)
        VALUES (N'NEXORA10K', N'Giảm 10.000đ đơn từ 50.000đ (Demo)', N'Fixed', 10000.00, 50000, NULL,
                '2026-01-01T00:00:00+07:00', '2027-12-31T23:59:59+07:00', 500, 10, 1);

    IF NOT EXISTS (SELECT 1 FROM dbo.Promotions WHERE Code = N'NEXORA10P')
        INSERT dbo.Promotions (Code, PromoName, DiscountType, DiscountValue, MinOrderAmount, MaxDiscountAmount, StartDate, EndDate, TotalUsageLimit, PerCustomerUsageLimit, IsActive)
        VALUES (N'NEXORA10P', N'Giảm 10% tối đa 25.000đ (Demo)', N'Percent', 10.00, 30000, 25000,
                '2026-01-01T00:00:00+07:00', '2027-12-31T23:59:59+07:00', 500, 10, 1);

    -- 6. Nhập tồn ban đầu (+20 phần) cho 6 món tiêu biểu nếu đã nạp NexoraMenuSeed.sql
    -- Dùng OperationKey duy nhất để chạy lặp hoàn toàn idempotent và giữ lịch sử kho minh bạch.
    DECLARE @SeedStock TABLE (
        ProductName nvarchar(150) NOT NULL,
        OpKey nvarchar(200) NOT NULL,
        Qty int NOT NULL
    );
    INSERT @SeedStock (ProductName, OpKey, Qty) VALUES
        (N'Coca-Cola', N'DemoTrialSeed:Receive:coca-cola', 20),
        (N'Sting dâu', N'DemoTrialSeed:Receive:sting-dau', 20),
        (N'Trà đào cam sả', N'DemoTrialSeed:Receive:tra-dao-cam-sa', 20),
        (N'Mì xào bò', N'DemoTrialSeed:Receive:mi-xao-bo', 20),
        (N'Cơm gà xối mỡ', N'DemoTrialSeed:Receive:com-ga-xoi-mo', 20),
        (N'Tiếp Trận', N'DemoTrialSeed:Receive:combo-tiep-tran', 20);

    DECLARE @AddedMovements int = 0;
    DECLARE @Now datetimeoffset(7) = SYSDATETIMEOFFSET();
    DECLARE @ProdName nvarchar(150), @OpKey nvarchar(200), @Qty int;

    DECLARE stock_cursor CURSOR LOCAL FAST_FORWARD FOR
        SELECT ProductName, OpKey, Qty FROM @SeedStock;
    OPEN stock_cursor;
    FETCH NEXT FROM stock_cursor INTO @ProdName, @OpKey, @Qty;
    WHILE @@FETCH_STATUS = 0
    BEGIN
        IF NOT EXISTS (SELECT 1 FROM dbo.InventoryTransactions WHERE OperationKey = @OpKey)
        BEGIN
            DECLARE @ProductId int = NULL, @Before int = NULL;
            SELECT TOP 1 @ProductId = ProductId, @Before = Stock
            FROM dbo.Products WITH (UPDLOCK, HOLDLOCK)
            WHERE ProductName = @ProdName
            ORDER BY ProductId;

            IF @ProductId IS NOT NULL
            BEGIN
                UPDATE dbo.Products SET Stock = @Before + @Qty WHERE ProductId = @ProductId;
                INSERT dbo.InventoryTransactions
                    (ProductId, EmployeeId, Type, Quantity, ReferenceType, OperationKey, ReceiptId, OrderId, OrderDetailId, [Before], [After], Reason, CreatedAt)
                VALUES
                    (@ProductId, NULL, N'Receive', @Qty, N'Manual', @OpKey, NULL, NULL, NULL, @Before, @Before + @Qty, N'Nạp tồn khởi tạo DB thử (DemoTrialSeed)', @Now);
                SET @AddedMovements = @AddedMovements + 1;
            END
        END
        FETCH NEXT FROM stock_cursor INTO @ProdName, @OpKey, @Qty;
    END
    CLOSE stock_cursor;
    DEALLOCATE stock_cursor;

    COMMIT TRANSACTION;
    SELECT @AddedComputers AS AddedComputers, @AddedMovements AS AddedStockMovements;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
