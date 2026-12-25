-- SQL Server: tạo 2 bảng của module "Hồ sơ tiến độ".
-- Chỉ thêm bảng mới, không sửa hay xóa bảng / dữ liệu cũ. Chạy lại nhiều lần vẫn an toàn.
-- Trước khi chạy: backup database và chọn đúng database của ứng dụng.
-- Chạy script này TRƯỚC khi chép bản publish mới lên IIS.
SET XACT_ABORT ON;
BEGIN TRANSACTION;

IF OBJECT_ID(N'dbo.progress_records', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.progress_records
    (
        id                     uniqueidentifier NOT NULL CONSTRAINT PK_progress_records PRIMARY KEY,
        customer_name          nvarchar(255)    NOT NULL,
        customer_cif           nvarchar(50)     NOT NULL,
        record_name            nvarchar(255)    NOT NULL,
        start_date             date             NOT NULL,
        term_months            int              NOT NULL,
        due_date               date             NOT NULL,
        notes                  nvarchar(1000)   NULL,
        status                 nvarchar(20)     NOT NULL,
        source_document_id     uniqueidentifier NULL,
        source_document_number nvarchar(50)     NULL,
        source_department_code nvarchar(20)     NULL,
        created_by_user_id     uniqueidentifier NOT NULL,
        created_by_name        nvarchar(100)    NOT NULL,
        created_at             datetime2        NOT NULL,
        updated_at             datetime2        NOT NULL,
        closed_at              datetime2        NULL,
        closed_by_name         nvarchar(100)    NULL,
        close_reason           nvarchar(1000)   NULL
    );
    CREATE INDEX IX_progress_records_source_document_id ON dbo.progress_records (source_document_id);
    CREATE INDEX IX_progress_records_status_due_date ON dbo.progress_records (status, due_date);
END;

IF OBJECT_ID(N'dbo.progress_record_logs', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.progress_record_logs
    (
        id                   uniqueidentifier NOT NULL CONSTRAINT PK_progress_record_logs PRIMARY KEY,
        progress_record_id   uniqueidentifier NOT NULL
            CONSTRAINT FK_progress_record_logs_progress_records_progress_record_id
            REFERENCES dbo.progress_records (id) ON DELETE CASCADE,
        [action]             nvarchar(50)     NOT NULL,
        detail               nvarchar(4000)   NULL,
        performed_by_user_id uniqueidentifier NOT NULL,
        performed_by_name    nvarchar(100)    NOT NULL,
        created_at           datetime2        NOT NULL
    );
    CREATE INDEX IX_progress_record_logs_progress_record_id ON dbo.progress_record_logs (progress_record_id);
END;

COMMIT TRANSACTION;
