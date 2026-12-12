using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskFlow.DataAccess.Migrations
{
    // f12 §8.2 M3 / ADR 0011 §8: hand-written on purpose. EF scaffolded an
    // AlterColumn with defaultValue 0 (which would silently turn a NULL into
    // project 0) followed by two more statements. On MySQL each DDL statement
    // commits on its own, so a failure on the FK after the MODIFY would leave
    // a half-migrated table. Instead: (1) a guard that refuses while any
    // task lacks a project, then (2) ONE atomic ALTER TABLE. The model
    // snapshot (RequireTaskProjectId.Designer.cs) describes the same end
    // state: ProjectId bigint NOT NULL, FK_Tasks_Projects_ProjectId RESTRICT,
    // IX_Tasks_ProjectId_IsDeleted_Status, and no separate FK index.
    //
    // Guard (Gate B decision): a temporary stored procedure, because SIGNAL
    // works only inside a stored program. Sent without DELIMITER, which is a
    // mysql-CLI construct only; MySqlConnector sends the CREATE PROCEDURE as
    // one statement and the server parses the BEGIN...END body. Local
    // DECLAREd variables, no @user variables. Needs CREATE ROUTINE (ALTER
    // ROUTINE and EXECUTE follow from automatic_sp_privileges = 1). If it
    // fails, nothing has changed; the procedure may remain, and the leading
    // DROP ... IF EXISTS makes a re-run clean.
    //
    // Documented fallback if stored procedures are ever not allowed (needs
    // only CREATE TEMPORARY TABLES; fails with "Check constraint
    // 'F12_M3_tasks_without_project' is violated."):
    //   CREATE TEMPORARY TABLE `F12_M3_Guard` (missing_count BIGINT NOT NULL,
    //       CONSTRAINT `F12_M3_tasks_without_project` CHECK (missing_count = 0));
    //   INSERT INTO `F12_M3_Guard` SELECT COUNT(*) FROM `Tasks` WHERE `ProjectId` IS NULL;
    //   DROP TEMPORARY TABLE `F12_M3_Guard`;
    public partial class RequireTaskProjectId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP PROCEDURE IF EXISTS `F12_M3_Guard`;");

            // Counts soft-deleted rows too: every task must have a project.
            migrationBuilder.Sql("""
                CREATE PROCEDURE `F12_M3_Guard`()
                BEGIN
                    DECLARE missing_count BIGINT DEFAULT 0;
                    DECLARE msg VARCHAR(128);
                    SELECT COUNT(*) INTO missing_count FROM `Tasks` WHERE `ProjectId` IS NULL;
                    IF missing_count > 0 THEN
                        SET msg = CONCAT('F12 M3: ', missing_count, ' tasks have no project');
                        SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = msg;
                    END IF;
                END;
                """);

            migrationBuilder.Sql("CALL `F12_M3_Guard`();");
            migrationBuilder.Sql("DROP PROCEDURE `F12_M3_Guard`;");

            // One statement, atomic DDL on MySQL 8 InnoDB: either fully applied
            // or the table is left as it was. A table copy (NOT NULL plus a
            // checked FK), which blocks writes to Tasks while it runs. Strict
            // sql_mode would also refuse the MODIFY on a NULL row - a second
            // safety behind the guard.
            migrationBuilder.Sql("""
                ALTER TABLE `Tasks`
                    MODIFY `ProjectId` bigint NOT NULL,
                    ADD INDEX `IX_Tasks_ProjectId_IsDeleted_Status` (`ProjectId`, `IsDeleted`, `Status`),
                    ADD CONSTRAINT `FK_Tasks_Projects_ProjectId` FOREIGN KEY (`ProjectId`) REFERENCES `Projects` (`Id`) ON DELETE RESTRICT;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // One statement, same reasoning as Up: drops the FK and the index
            // and makes the column nullable again. Values stay; M2's Down
            // clears them.
            migrationBuilder.Sql("""
                ALTER TABLE `Tasks`
                    DROP FOREIGN KEY `FK_Tasks_Projects_ProjectId`,
                    DROP INDEX `IX_Tasks_ProjectId_IsDeleted_Status`,
                    MODIFY `ProjectId` bigint NULL;
                """);
        }
    }
}
