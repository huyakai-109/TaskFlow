using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace TaskFlow.DataAccess.Migrations
{
    // f12 §8.2 M2 / ADR 0011 §8: moves today's data into the "Default"
    // project. DML only (INSERT/UPDATE/DELETE), so EF runs Up in one
    // transaction together with its __EFMigrationsHistory row: all or nothing.
    //
    // Ids are literals on purpose - an applied migration must keep its
    // meaning even if a constant is edited later. Their sources, checked on
    // 2026-12-11:
    //   Role 1 = RolePolicies.Admin.Id, 3 = RolePolicies.Manager.Id,
    //   4 = RolePolicies.Member.Id (seeded by RoleConfiguration).
    //   NOT the AccountRole enum, whose values (1/2/3) are request binding only.
    //   Project 1 = ProjectConstants.DefaultProjectId (Gate A Q1).
    //   ProjectRole: Manager = 1, Member = 2.
    //   ProjectHistoryEvent.Created = 1.
    //
    // Role mapping (Gate A Q8, D6): a user's role is their LOWEST RoleId.
    // Lowest 3 -> project Manager, lowest 4 -> project Member. Lowest 1
    // (any Admin, including Admin + another role) -> excluded. No role, or any
    // other id -> excluded.
    public partial class BackfillDefaultProject : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Creates project 1 "Default" only if there is data to move (Q18:
            // any task, or any non-deleted user whose lowest role is Manager or
            // Member) and project 1 does not exist yet. A re-run finds Id 1 and
            // inserts nothing. Projects is new in M1, so Id 1 can only ever be
            // this row.
            migrationBuilder.Sql("""
                INSERT INTO `Projects` (`Id`, `Name`, `Description`, `Version`, `IsDeleted`, `CreatedBy`, `CreatedAt`, `UpdatedBy`, `UpdatedAt`)
                SELECT 1, 'Default', NULL, UUID(), 0, 0, UTC_TIMESTAMP(6), 0, UTC_TIMESTAMP(6)
                FROM DUAL
                WHERE NOT EXISTS (SELECT 1 FROM `Projects` WHERE `Id` = 1)
                  AND (EXISTS (SELECT 1 FROM `Tasks`)
                       OR EXISTS (SELECT 1
                                  FROM `UserRoles` AS ur
                                  INNER JOIN `Users` AS u ON u.`Id` = ur.`UserId`
                                  WHERE u.`IsDeleted` = 0
                                  GROUP BY ur.`UserId`
                                  HAVING MIN(ur.`RoleId`) IN (3, 4)));
                """);

            // Adds every non-deleted user (deactivated included, Q20) whose
            // lowest role is Manager (3) or Member (4) to project 1 with the
            // equivalent project role. Runs only if project 1 exists, and skips
            // anyone already in it, so a re-run inserts nothing (the unique
            // index UX_ProjectMembers_ProjectId_UserId would also refuse a
            // duplicate).
            migrationBuilder.Sql("""
                INSERT INTO `ProjectMembers` (`ProjectId`, `UserId`, `Role`, `CreatedBy`, `CreatedAt`, `UpdatedBy`, `UpdatedAt`)
                SELECT 1, eligible.`UserId`, CASE eligible.`LowestRoleId` WHEN 3 THEN 1 ELSE 2 END, 0, UTC_TIMESTAMP(6), 0, UTC_TIMESTAMP(6)
                FROM (SELECT ur.`UserId`, MIN(ur.`RoleId`) AS `LowestRoleId`
                      FROM `UserRoles` AS ur
                      INNER JOIN `Users` AS u ON u.`Id` = ur.`UserId`
                      WHERE u.`IsDeleted` = 0
                      GROUP BY ur.`UserId`
                      HAVING MIN(ur.`RoleId`) IN (3, 4)) AS eligible
                WHERE EXISTS (SELECT 1 FROM `Projects` WHERE `Id` = 1)
                  AND NOT EXISTS (SELECT 1 FROM `ProjectMembers` AS pm
                                  WHERE pm.`ProjectId` = 1 AND pm.`UserId` = eligible.`UserId`);
                """);

            // Puts every task without a project into project 1, soft-deleted
            // tasks included (otherwise M3's guard refuses). Tasks held or
            // reviewed by an Admin move too and keep their assignee/reviewer
            // (Q6: counted by the report, not changed). UpdatedAt and Version
            // are deliberately untouched: Reports read UpdatedAt of deleted
            // tasks, and open clients keep valid version tokens. Touches only
            // ProjectId IS NULL rows, so a re-run updates nothing.
            migrationBuilder.Sql("""
                UPDATE `Tasks`
                SET `ProjectId` = 1
                WHERE `ProjectId` IS NULL
                  AND EXISTS (SELECT 1 FROM `Projects` WHERE `Id` = 1);
                """);

            // One Created history row for project 1, actor NULL (= system, the
            // backfill), the name in ToValue. Skipped if project 1 is missing or
            // already has a system Created row, so a re-run inserts nothing.
            migrationBuilder.Sql("""
                INSERT INTO `ProjectHistories` (`ProjectId`, `Event`, `ActorUserId`, `SubjectUserId`, `FromValue`, `ToValue`, `CreatedBy`, `CreatedAt`, `UpdatedBy`, `UpdatedAt`)
                SELECT 1, 1, NULL, NULL, NULL, 'Default', 0, UTC_TIMESTAMP(6), 0, UTC_TIMESTAMP(6)
                FROM DUAL
                WHERE EXISTS (SELECT 1 FROM `Projects` WHERE `Id` = 1)
                  AND NOT EXISTS (SELECT 1 FROM `ProjectHistories`
                                  WHERE `ProjectId` = 1 AND `Event` = 1 AND `ActorUserId` IS NULL);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // REFUSES when projects have been used since the rollout, so real
            // project data is never dropped silently (restore the backup
            // instead, spec §8.3 "Rollback"). Blocking rows:
            //   - any project other than 1 (deleted or not), or
            //   - any ProjectHistories row of project 1 other than M2's own
            //     system Created row (a rename or a membership change after
            //     the rollout; its FK to Projects would block the delete anyway).
            // The guard is a TEMPORARY table with a CHECK, not a stored
            // procedure: CREATE/DROP TEMPORARY TABLE do not implicitly commit in
            // MySQL, so the guard and the four statements below stay in Down's
            // one transaction. A refusal fails the INSERT with "Check constraint
            // 'F12_M2_down_refused_projects_in_use' is violated." and changes
            // nothing.
            migrationBuilder.Sql("DROP TEMPORARY TABLE IF EXISTS `F12_M2_Down_Guard`;");

            migrationBuilder.Sql("""
                CREATE TEMPORARY TABLE `F12_M2_Down_Guard` (
                    `blocking_rows` BIGINT NOT NULL,
                    CONSTRAINT `F12_M2_down_refused_projects_in_use` CHECK (`blocking_rows` = 0));
                """);

            migrationBuilder.Sql("""
                INSERT INTO `F12_M2_Down_Guard` (`blocking_rows`)
                SELECT (SELECT COUNT(*) FROM `Projects` WHERE `Id` <> 1)
                     + (SELECT COUNT(*) FROM `ProjectHistories`
                        WHERE `ProjectId` = 1 AND NOT (`Event` = 1 AND `ActorUserId` IS NULL));
                """);

            migrationBuilder.Sql("DROP TEMPORARY TABLE `F12_M2_Down_Guard`;");

            // Undo, reached only when project 1 is the only project and
            // unchanged since M2. Each statement is a no-op on a second run.
            // M3's Down has already made Tasks.ProjectId nullable again.
            migrationBuilder.Sql("UPDATE `Tasks` SET `ProjectId` = NULL WHERE `ProjectId` = 1;");
            migrationBuilder.Sql("DELETE FROM `ProjectMembers` WHERE `ProjectId` = 1;");
            migrationBuilder.Sql("DELETE FROM `ProjectHistories` WHERE `ProjectId` = 1;");
            migrationBuilder.Sql("DELETE FROM `Projects` WHERE `Id` = 1;");
        }
    }
}
