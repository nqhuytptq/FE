-- SQL Server: thêm cột liên kết chứng từ PQLN mượn từ chứng từ của phòng bán hàng.
-- Chỉ thêm 1 cột cho phép trống, không sửa hay xóa dữ liệu cũ. Chạy lại nhiều lần vẫn an toàn.
-- Trước khi chạy: backup database và chọn đúng database của ứng dụng.
-- Chạy script này TRƯỚC khi chép bản publish mới lên IIS.
IF COL_LENGTH(N'dbo.debt_items', N'borrowed_from_item_id') IS NULL
BEGIN
    ALTER TABLE dbo.debt_items ADD borrowed_from_item_id uniqueidentifier NULL;
END
