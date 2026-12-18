using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DebtManagement.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Sync_And_Upgrade_Kpi_Sla : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND COLUMN_NAME = 'due_date');
SET @sql = IF(@exists > 0, 'ALTER TABLE `debt_documents` DROP COLUMN `due_date`;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'kpi_configs' AND COLUMN_NAME = 'sla_pdv_to_pkt_days');
SET @sql = IF(@exists = 0, 'ALTER TABLE `kpi_configs` ADD `sla_pdv_to_pkt_days` int NOT NULL DEFAULT 0;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'kpi_configs' AND COLUMN_NAME = 'sla_pkh_to_pdv_days');
SET @sql = IF(@exists = 0, 'ALTER TABLE `kpi_configs` ADD `sla_pkh_to_pdv_days` int NOT NULL DEFAULT 0;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'kpi_configs' AND COLUMN_NAME = 'sla_pkh_to_pqln_days');
SET @sql = IF(@exists = 0, 'ALTER TABLE `kpi_configs` ADD `sla_pkh_to_pqln_days` int NOT NULL DEFAULT 0;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'kpi_configs' AND COLUMN_NAME = 'sla_pqln_to_pdv_days');
SET @sql = IF(@exists = 0, 'ALTER TABLE `kpi_configs` ADD `sla_pqln_to_pdv_days` int NOT NULL DEFAULT 0;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_items' AND COLUMN_NAME = 'quantity');
SET @sql = IF(@exists = 0, 'ALTER TABLE `debt_items` ADD `quantity` int NOT NULL DEFAULT 1;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND COLUMN_NAME = 'pdv_final_verifier_id');
SET @sql = IF(@exists = 0, 'ALTER TABLE `debt_documents` ADD `pdv_final_verifier_id` char(36) COLLATE ascii_general_ci NULL;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND COLUMN_NAME = 'pkt_confirmed_at');
SET @sql = IF(@exists = 0, 'ALTER TABLE `debt_documents` ADD `pkt_confirmed_at` datetime(6) NULL;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND COLUMN_NAME = 'pkt_confirmed_by_id');
SET @sql = IF(@exists = 0, 'ALTER TABLE `debt_documents` ADD `pkt_confirmed_by_id` char(36) COLLATE ascii_general_ci NULL;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND COLUMN_NAME = 'pkt_received_at');
SET @sql = IF(@exists = 0, 'ALTER TABLE `debt_documents` ADD `pkt_received_at` datetime(6) NULL;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND COLUMN_NAME = 'pkt_receiver_id');
SET @sql = IF(@exists = 0, 'ALTER TABLE `debt_documents` ADD `pkt_receiver_id` char(36) COLLATE ascii_general_ci NULL;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND COLUMN_NAME = 'pkt_reject_reason');
SET @sql = IF(@exists = 0, 'ALTER TABLE `debt_documents` ADD `pkt_reject_reason` varchar(2000) NULL;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND COLUMN_NAME = 'pkt_rejected_at');
SET @sql = IF(@exists = 0, 'ALTER TABLE `debt_documents` ADD `pkt_rejected_at` datetime(6) NULL;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND COLUMN_NAME = 'pkt_rejected_by_id');
SET @sql = IF(@exists = 0, 'ALTER TABLE `debt_documents` ADD `pkt_rejected_by_id` char(36) COLLATE ascii_general_ci NULL;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND COLUMN_NAME = 'pkt_rejected_by_name');
SET @sql = IF(@exists = 0, 'ALTER TABLE `debt_documents` ADD `pkt_rejected_by_name` varchar(100) NULL;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND COLUMN_NAME = 'pkt_transferred_at');
SET @sql = IF(@exists = 0, 'ALTER TABLE `debt_documents` ADD `pkt_transferred_at` datetime(6) NULL;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND COLUMN_NAME = 'pkt_transferred_by_id');
SET @sql = IF(@exists = 0, 'ALTER TABLE `debt_documents` ADD `pkt_transferred_by_id` char(36) COLLATE ascii_general_ci NULL;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND COLUMN_NAME = 'pqln_approved_at');
SET @sql = IF(@exists = 0, 'ALTER TABLE `debt_documents` ADD `pqln_approved_at` datetime(6) NULL;', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");

            migrationBuilder.UpdateData(
                table: "app_users",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000010"),
                column: "password_hash",
                value: "$2a$11$AncQuJEUGoPKfHRoUxJ0XOxIsdhsHtJRARP/yiL9WYJsa/wU0Uuf2");

            migrationBuilder.UpdateData(
                table: "app_users",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000011"),
                column: "password_hash",
                value: "$2a$11$XRnnG29POYuwXAhZkmRnQuJse//0mkjwxjGj09VHVJygyCxek2zkG");

            migrationBuilder.UpdateData(
                table: "app_users",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000012"),
                column: "password_hash",
                value: "$2a$11$ITU90EvySLnwGbA6uGMf1uyc/zL7RRhB9HlkN4csmNvd7jvFrw3pC");

            migrationBuilder.UpdateData(
                table: "app_users",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000021"),
                column: "password_hash",
                value: "$2a$11$XRnnG29POYuwXAhZkmRnQuJse//0mkjwxjGj09VHVJygyCxek2zkG");

            migrationBuilder.UpdateData(
                table: "app_users",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000022"),
                column: "password_hash",
                value: "$2a$11$ITU90EvySLnwGbA6uGMf1uyc/zL7RRhB9HlkN4csmNvd7jvFrw3pC");

            migrationBuilder.UpdateData(
                table: "app_users",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000031"),
                column: "password_hash",
                value: "$2a$11$XRnnG29POYuwXAhZkmRnQuJse//0mkjwxjGj09VHVJygyCxek2zkG");

            migrationBuilder.UpdateData(
                table: "app_users",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000032"),
                column: "password_hash",
                value: "$2a$11$ITU90EvySLnwGbA6uGMf1uyc/zL7RRhB9HlkN4csmNvd7jvFrw3pC");

            migrationBuilder.UpdateData(
                table: "kpi_configs",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000100"),
                columns: new[] { "sla_pdv_to_pkt_days", "sla_pkh_to_pdv_days", "sla_pkh_to_pqln_days", "sla_pqln_to_pdv_days" },
                values: new object[] { 3, 9, 6, 3 });
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND INDEX_NAME = 'IX_debt_documents_pdv_final_verifier_id');
SET @sql = IF(@exists = 0, 'CREATE INDEX `IX_debt_documents_pdv_final_verifier_id` ON `debt_documents` (`pdv_final_verifier_id`);', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.STATISTICS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND INDEX_NAME = 'IX_debt_documents_pkt_receiver_id');
SET @sql = IF(@exists = 0, 'CREATE INDEX `IX_debt_documents_pkt_receiver_id` ON `debt_documents` (`pkt_receiver_id`);', 'SELECT 1;');
PREPARE stmt FROM @sql; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @fk_exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS WHERE CONSTRAINT_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND CONSTRAINT_NAME = 'FK_debt_documents_app_users_pdv_final_verifier_id');
SET @ref_def = (
    SELECT CONCAT(
        COLUMN_TYPE,
        IF(CHARACTER_SET_NAME IS NOT NULL, CONCAT(' CHARACTER SET ', CHARACTER_SET_NAME), ''),
        IF(COLLATION_NAME IS NOT NULL, CONCAT(' COLLATE ', COLLATION_NAME), '')
    )
    FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'app_users' AND COLUMN_NAME = 'id'
    LIMIT 1
);
SET @is_null = (
    SELECT IF(IS_NULLABLE = 'YES', 'NULL', 'NOT NULL')
    FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND COLUMN_NAME = 'pdv_final_verifier_id'
    LIMIT 1
);
SET @sql_mod = IF(@fk_exists = 0 AND @ref_def IS NOT NULL AND @is_null IS NOT NULL,
    CONCAT('ALTER TABLE `debt_documents` MODIFY COLUMN `pdv_final_verifier_id` ', @ref_def, ' ', @is_null, ';'),
    'SELECT 1;'
);
PREPARE stmt FROM @sql_mod; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql_clean = IF(@fk_exists = 0 AND @is_null = 'NULL',
    'UPDATE `debt_documents` SET `pdv_final_verifier_id` = NULL WHERE `pdv_final_verifier_id` IS NOT NULL AND `pdv_final_verifier_id` NOT IN (SELECT `id` FROM `app_users`);',
    'SELECT 1;'
);
PREPARE stmt FROM @sql_clean; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql_fk = IF(@fk_exists = 0, 'ALTER TABLE `debt_documents` ADD CONSTRAINT `FK_debt_documents_app_users_pdv_final_verifier_id` FOREIGN KEY (`pdv_final_verifier_id`) REFERENCES `app_users` (`id`) ON DELETE SET NULL;', 'SELECT 1;');
PREPARE stmt FROM @sql_fk; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
            migrationBuilder.Sql(@"
SET @fk_exists = (SELECT COUNT(*) FROM INFORMATION_SCHEMA.TABLE_CONSTRAINTS WHERE CONSTRAINT_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND CONSTRAINT_NAME = 'FK_debt_documents_app_users_pkt_receiver_id');
SET @ref_def = (
    SELECT CONCAT(
        COLUMN_TYPE,
        IF(CHARACTER_SET_NAME IS NOT NULL, CONCAT(' CHARACTER SET ', CHARACTER_SET_NAME), ''),
        IF(COLLATION_NAME IS NOT NULL, CONCAT(' COLLATE ', COLLATION_NAME), '')
    )
    FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'app_users' AND COLUMN_NAME = 'id'
    LIMIT 1
);
SET @is_null = (
    SELECT IF(IS_NULLABLE = 'YES', 'NULL', 'NOT NULL')
    FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'debt_documents' AND COLUMN_NAME = 'pkt_receiver_id'
    LIMIT 1
);
SET @sql_mod = IF(@fk_exists = 0 AND @ref_def IS NOT NULL AND @is_null IS NOT NULL,
    CONCAT('ALTER TABLE `debt_documents` MODIFY COLUMN `pkt_receiver_id` ', @ref_def, ' ', @is_null, ';'),
    'SELECT 1;'
);
PREPARE stmt FROM @sql_mod; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql_clean = IF(@fk_exists = 0 AND @is_null = 'NULL',
    'UPDATE `debt_documents` SET `pkt_receiver_id` = NULL WHERE `pkt_receiver_id` IS NOT NULL AND `pkt_receiver_id` NOT IN (SELECT `id` FROM `app_users`);',
    'SELECT 1;'
);
PREPARE stmt FROM @sql_clean; EXECUTE stmt; DEALLOCATE PREPARE stmt;

SET @sql_fk = IF(@fk_exists = 0, 'ALTER TABLE `debt_documents` ADD CONSTRAINT `FK_debt_documents_app_users_pkt_receiver_id` FOREIGN KEY (`pkt_receiver_id`) REFERENCES `app_users` (`id`) ON DELETE SET NULL;', 'SELECT 1;');
PREPARE stmt FROM @sql_fk; EXECUTE stmt; DEALLOCATE PREPARE stmt;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_debt_documents_app_users_pdv_final_verifier_id",
                table: "debt_documents");

            migrationBuilder.DropForeignKey(
                name: "FK_debt_documents_app_users_pkt_receiver_id",
                table: "debt_documents");

            migrationBuilder.DropIndex(
                name: "IX_debt_documents_pdv_final_verifier_id",
                table: "debt_documents");

            migrationBuilder.DropIndex(
                name: "IX_debt_documents_pkt_receiver_id",
                table: "debt_documents");

            migrationBuilder.DropColumn(
                name: "sla_pdv_to_pkt_days",
                table: "kpi_configs");

            migrationBuilder.DropColumn(
                name: "sla_pkh_to_pdv_days",
                table: "kpi_configs");

            migrationBuilder.DropColumn(
                name: "sla_pkh_to_pqln_days",
                table: "kpi_configs");

            migrationBuilder.DropColumn(
                name: "sla_pqln_to_pdv_days",
                table: "kpi_configs");

            migrationBuilder.DropColumn(
                name: "quantity",
                table: "debt_items");

            migrationBuilder.DropColumn(
                name: "pdv_final_verifier_id",
                table: "debt_documents");

            migrationBuilder.DropColumn(
                name: "pkt_confirmed_at",
                table: "debt_documents");

            migrationBuilder.DropColumn(
                name: "pkt_confirmed_by_id",
                table: "debt_documents");

            migrationBuilder.DropColumn(
                name: "pkt_received_at",
                table: "debt_documents");

            migrationBuilder.DropColumn(
                name: "pkt_receiver_id",
                table: "debt_documents");

            migrationBuilder.DropColumn(
                name: "pkt_reject_reason",
                table: "debt_documents");

            migrationBuilder.DropColumn(
                name: "pkt_rejected_at",
                table: "debt_documents");

            migrationBuilder.DropColumn(
                name: "pkt_rejected_by_id",
                table: "debt_documents");

            migrationBuilder.DropColumn(
                name: "pkt_rejected_by_name",
                table: "debt_documents");

            migrationBuilder.DropColumn(
                name: "pkt_transferred_at",
                table: "debt_documents");

            migrationBuilder.DropColumn(
                name: "pkt_transferred_by_id",
                table: "debt_documents");

            migrationBuilder.DropColumn(
                name: "pqln_approved_at",
                table: "debt_documents");

            migrationBuilder.AddColumn<DateOnly>(
                name: "due_date",
                table: "debt_documents",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            migrationBuilder.UpdateData(
                table: "app_users",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000010"),
                column: "password_hash",
                value: "$2a$11$V2jlU9uO0OcqSMB//F3kyOLSsIIv85f0EkAybGVmpQwcaLZ0zalvi");

            migrationBuilder.UpdateData(
                table: "app_users",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000011"),
                column: "password_hash",
                value: "$2a$11$uYt.RmdUutU5MGe23nB7Jua5uj4geU//.XwBpTBduDtjJBhQF6Puu");

            migrationBuilder.UpdateData(
                table: "app_users",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000012"),
                column: "password_hash",
                value: "$2a$11$lI6MWdT9iHnC7w6glKofy.NEFc3lRvgno8jMp8jYpWLaGuEp.oqAm");

            migrationBuilder.UpdateData(
                table: "app_users",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000021"),
                column: "password_hash",
                value: "$2a$11$uYt.RmdUutU5MGe23nB7Jua5uj4geU//.XwBpTBduDtjJBhQF6Puu");

            migrationBuilder.UpdateData(
                table: "app_users",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000022"),
                column: "password_hash",
                value: "$2a$11$lI6MWdT9iHnC7w6glKofy.NEFc3lRvgno8jMp8jYpWLaGuEp.oqAm");

            migrationBuilder.UpdateData(
                table: "app_users",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000031"),
                column: "password_hash",
                value: "$2a$11$uYt.RmdUutU5MGe23nB7Jua5uj4geU//.XwBpTBduDtjJBhQF6Puu");

            migrationBuilder.UpdateData(
                table: "app_users",
                keyColumn: "id",
                keyValue: new Guid("00000000-0000-0000-0000-000000000032"),
                column: "password_hash",
                value: "$2a$11$lI6MWdT9iHnC7w6glKofy.NEFc3lRvgno8jMp8jYpWLaGuEp.oqAm");
        }
    }
}




