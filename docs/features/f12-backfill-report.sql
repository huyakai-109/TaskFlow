-- F12 backfill count report (spec §8.3 steps 3 and 5).
--
-- READ-ONLY. This file contains SELECT statements only: it never inserts,
-- updates, deletes or changes the schema. Run it against `mydb` after M1
-- (AddProjects) and before M2 (step 3), then again after M2 (step 5), and
-- compare the two result sets. Every number in step 5 must match step 3 as
-- described in the "expect" column; otherwise stop and restore the backup.
--
-- Role ids are the seeded Role rows: 1 Admin, 3 Manager, 4 Member
-- (RolePolicies.Admin.Id / Manager.Id / Member.Id). A user's role for the
-- backfill is their LOWEST role id, so a user holding Admin plus another
-- role counts as Admin and is excluded from Default (D6, Gate A Q8).
-- Project 1 is "Default" (ProjectConstants.DefaultProjectId).

WITH lowest_role AS (
    SELECT ur.`UserId`, MIN(ur.`RoleId`) AS `RoleId`
    FROM `UserRoles` AS ur
    GROUP BY ur.`UserId`
),
admin_users AS (
    SELECT `UserId` FROM lowest_role WHERE `RoleId` = 1
)
SELECT 'tasks_total' AS metric, COUNT(*) AS value,
       'step 5: equal to step 3' AS expect
FROM `Tasks`
UNION ALL
SELECT 'tasks_soft_deleted', COUNT(*), 'step 5: equal to step 3'
FROM `Tasks` WHERE `IsDeleted` = 1
UNION ALL
SELECT 'tasks_project_null', COUNT(*), 'step 3: = tasks_total; step 5: 0'
FROM `Tasks` WHERE `ProjectId` IS NULL
UNION ALL
SELECT 'tasks_in_default', COUNT(*), 'step 3: 0; step 5: = tasks_total'
FROM `Tasks` WHERE `ProjectId` = 1
UNION ALL
SELECT 'users_manager_active', COUNT(*), 'step 5: equal to step 3'
FROM `Users` AS u JOIN lowest_role AS lr ON lr.`UserId` = u.`Id`
WHERE u.`IsDeleted` = 0 AND lr.`RoleId` = 3 AND u.`DeactivatedAt` IS NULL
UNION ALL
SELECT 'users_manager_deactivated', COUNT(*), 'step 5: equal to step 3'
FROM `Users` AS u JOIN lowest_role AS lr ON lr.`UserId` = u.`Id`
WHERE u.`IsDeleted` = 0 AND lr.`RoleId` = 3 AND u.`DeactivatedAt` IS NOT NULL
UNION ALL
SELECT 'users_member_active', COUNT(*), 'step 5: equal to step 3'
FROM `Users` AS u JOIN lowest_role AS lr ON lr.`UserId` = u.`Id`
WHERE u.`IsDeleted` = 0 AND lr.`RoleId` = 4 AND u.`DeactivatedAt` IS NULL
UNION ALL
SELECT 'users_member_deactivated', COUNT(*), 'step 5: equal to step 3'
FROM `Users` AS u JOIN lowest_role AS lr ON lr.`UserId` = u.`Id`
WHERE u.`IsDeleted` = 0 AND lr.`RoleId` = 4 AND u.`DeactivatedAt` IS NOT NULL
UNION ALL
SELECT 'users_admin_active', COUNT(*), 'step 5: equal to step 3'
FROM `Users` AS u JOIN lowest_role AS lr ON lr.`UserId` = u.`Id`
WHERE u.`IsDeleted` = 0 AND lr.`RoleId` = 1 AND u.`DeactivatedAt` IS NULL
UNION ALL
SELECT 'users_admin_deactivated', COUNT(*), 'step 5: equal to step 3'
FROM `Users` AS u JOIN lowest_role AS lr ON lr.`UserId` = u.`Id`
WHERE u.`IsDeleted` = 0 AND lr.`RoleId` = 1 AND u.`DeactivatedAt` IS NOT NULL
UNION ALL
SELECT 'users_admin_with_other_role', COUNT(*), 'excluded from Default (D6); equal in both steps'
FROM `Users` AS u JOIN lowest_role AS lr ON lr.`UserId` = u.`Id`
WHERE u.`IsDeleted` = 0 AND lr.`RoleId` = 1
  AND EXISTS (SELECT 1 FROM `UserRoles` AS ur WHERE ur.`UserId` = u.`Id` AND ur.`RoleId` <> 1)
UNION ALL
SELECT 'users_without_eligible_role', COUNT(*), 'no role, or lowest role not 1/3/4: excluded; equal in both steps'
FROM `Users` AS u LEFT JOIN lowest_role AS lr ON lr.`UserId` = u.`Id`
WHERE u.`IsDeleted` = 0 AND (lr.`RoleId` IS NULL OR lr.`RoleId` NOT IN (1, 3, 4))
UNION ALL
SELECT 'users_soft_deleted', COUNT(*), 'excluded from Default; equal in both steps'
FROM `Users` WHERE `IsDeleted` = 1
UNION ALL
SELECT 'tasks_held_by_admin', COUNT(*), 'Q6: left as they are; equal in both steps'
FROM `Tasks` WHERE `AssigneeId` IN (SELECT `UserId` FROM admin_users)
UNION ALL
SELECT 'tasks_reviewed_by_admin', COUNT(*), 'Q6: left as they are; equal in both steps'
FROM `Tasks` WHERE `ReviewerId` IN (SELECT `UserId` FROM admin_users)
UNION ALL
SELECT 'projects_total', COUNT(*), 'step 3: 0; step 5: 1 if there was data, else 0'
FROM `Projects`
UNION ALL
SELECT 'default_members_total', COUNT(*), 'step 3: 0; step 5: = the four users_manager_* + users_member_* rows'
FROM `ProjectMembers` WHERE `ProjectId` = 1
UNION ALL
SELECT 'default_members_manager', COUNT(*), 'step 5: = users_manager_active + users_manager_deactivated'
FROM `ProjectMembers` WHERE `ProjectId` = 1 AND `Role` = 1
UNION ALL
SELECT 'default_members_member', COUNT(*), 'step 5: = users_member_active + users_member_deactivated'
FROM `ProjectMembers` WHERE `ProjectId` = 1 AND `Role` = 2
UNION ALL
SELECT 'default_members_admin', COUNT(*), 'always 0'
FROM `ProjectMembers` WHERE `ProjectId` = 1 AND `UserId` IN (SELECT `UserId` FROM admin_users)
UNION ALL
SELECT 'default_history_created', COUNT(*), 'step 3: 0; step 5: 1 if Default exists'
FROM `ProjectHistories` WHERE `ProjectId` = 1 AND `Event` = 1 AND `ActorUserId` IS NULL;
