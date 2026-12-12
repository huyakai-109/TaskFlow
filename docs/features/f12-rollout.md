# F12 PR2 rollout runbook for `mydb` (M1 → M2 → M3)

> Written at PR2 Gate E (2026-12-12). **Not executed.** Every step that writes to `mydb` needs the user's explicit "go", given after step 1's backup exists. Source of truth for the design: `f12-roles-and-projects.md` §8.2–§8.4; this file is the operator's checklist.

Applies to the three PR2 migrations of `MyDbContext` only (`QuartzContext` is untouched):

| Step name | Migration id | What it does |
|---|---|---|
| M1 | `20261211141409_AddProjects` | New tables `Projects`, `ProjectMembers`, `ProjectHistories`; nullable `Tasks.ProjectId`; RoleClaim 1018 `CreateProjects` for Manager |
| M2 | `20261211142448_BackfillDefaultProject` | Data only, one transaction: project 1 "Default", its members, every task (soft-deleted included) into it, one `Created` history row |
| M3 | `20261211142551_RequireTaskProjectId` | Guard (refuses while any task has no project), then one atomic `ALTER TABLE Tasks` → `ProjectId NOT NULL` + FK + index |

The migration before M1 is `20261210145349_RemoveAdminProjectPermissions` (PR1).

Rehearsed on the scratch database `mydb_f12migration_test` by `F12MigrationStepTests` (M1, seed, M2, M2 re-run = 0 rows, M3 refused on a NULL row, M3, M3 Down, M2 Down refused while a second project exists, M2 Down). Never on `mydb`.

## Rules for the whole run

- **No passwords on a command line, in a file or in a log.** Inside the MySQL container the root password is the container's own environment variable `MYSQL_ROOT_PASSWORD`. Every command below hands it to the client as `MYSQL_PWD=$MYSQL_ROOT_PASSWORD`, inside a single-quoted `sh -c` string, so it is expanded in the container and never by your shell (and needs no nested quotes, which Windows PowerShell 5.1 would mangle). The client may warn that `MYSQL_PWD` is deprecated; that is expected. SQL goes in through stdin. `dotnet ef` reads `ConnectionStrings:MyDatabase` from the API's configuration; do not echo it.
- **The API stays stopped from step 1 until step 9.** `AutoMigration=false` stops start-up migrations, but in the Development environment start-up also runs the Development seed (`SeedDevelopmentUsersAsync`), which creates project 1 if it is missing. Started between M1 and M2 it would create Default outside M2 and the step 6 numbers would no longer match step 4.
- **`AutoMigration` is off by environment variable, never by editing `appsettings.json`.** It is read through `ConfigKeys.AutoMigration`; an environment variable named `AutoMigration` overrides the file and disappears with the shell.
- Stop at the first number or message that is not what the step expects, and restore (see "Rollback").

Shell used below: PowerShell, from the repository root. Container name from `BE/TaskFlow.Docker/docker-compose.yml`: `TaskFlow.MySql`.

## Steps

| # | Step | Command / check | Gate to continue |
|---|---|---|---|
| 0 | **Preconditions** | `git log -1` is the merged PR2 commit. `dotnet ef --version` prints a 9.x tool (if missing, installing it is a separate approval). `docker ps` lists `TaskFlow.MySql` as running. | all three true |
| 1 | **Stop the API** | Stop `dotnet run` / the `TaskFlow.Api` container (`docker stop TaskFlow.Api` if it runs in Docker). | `docker ps` shows no `TaskFlow.Api`; no `dotnet` process serving port 5198 |
| 2 | **Turn AutoMigration off for this shell** | `$env:AutoMigration = "false"` — keep this same PowerShell window open until step 9. Check: `echo $env:AutoMigration` prints `false`. | `false` |
| 3 | **Backup** | Write the dump inside the container, then copy it out byte for byte (a PowerShell `>` redirect would re-encode it as UTF-16 in Windows PowerShell 5.1 and break the restore):<br>`docker exec TaskFlow.MySql sh -c 'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysqldump -u root --single-transaction --routines --triggers --databases mydb > /tmp/mydb-before-f12.sql'`<br>`New-Item -ItemType Directory -Force "$env:USERPROFILE\taskflow-backups"`<br>`docker cp TaskFlow.MySql:/tmp/mydb-before-f12.sql "$env:USERPROFILE\taskflow-backups\mydb-before-f12-$(Get-Date -Format yyyyMMdd-HHmm).sql"`<br>The file goes outside the repository (never commit it). Check: the file is non-empty and its last line starts with `-- Dump completed`: `Get-Content <file> -Tail 1`. | backup file exists and ends with `-- Dump completed` |
| — | **STOP: the user gives "go" for M1** | | |
| 4a | **Apply M1** | `dotnet ef database update AddProjects --project BE/TaskFlow.DataAccess --startup-project BE/TaskFlow.Api --context MyDbContext` | command ends with `Done.` |
| 4b | **Schema check after M1** | `"SHOW TABLES LIKE 'Project%'; SELECT COUNT(*) AS null_project FROM Tasks WHERE ProjectId IS NULL; SELECT COUNT(*) AS tasks_total FROM Tasks; SELECT Id, ClaimValue FROM RoleClaims WHERE Id = 1018;" \| docker exec -i TaskFlow.MySql sh -c 'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysql -u root --table mydb'` | `Projects`, `ProjectMembers`, `ProjectHistories` listed; `null_project` = all tasks; row 1018 `CreateProjects` present |
| 4c | **Pre-backfill report (§8.3 step 3)** | `Get-Content docs/features/f12-backfill-report.sql -Raw \| docker exec -i TaskFlow.MySql sh -c 'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysql -u root --table mydb'` — save the output (`> "$env:USERPROFILE\taskflow-backups\f12-report-step3.txt"`). Read-only (SELECT only). | — |
| — | **STOP: the user reads the step 4c numbers** (tasks total / soft-deleted / NULL project; users by role and active state; tasks held or reviewed by an Admin, Q6) **and gives "go" for M2** | | |
| 5 | **Apply M2** | `dotnet ef database update BackfillDefaultProject --project BE/TaskFlow.DataAccess --startup-project BE/TaskFlow.Api --context MyDbContext` — DML only, one transaction: all or nothing. | `Done.` |
| 6 | **Post-backfill report (§8.3 step 5)** | Same command as 4c, saved as `f12-report-step5.txt`. Compare with step 4c using the report's own `expect` column: one Default project; members = Managers + Members (active and deactivated) from 4c; Admin members = 0; `tasks_project_null` = 0; `tasks_in_default` = `tasks_total`; totals unchanged. | every number as expected |
| — | **STOP: the user compares step 4c and step 6 and gives "go" for M3** | | |
| 7 | **Apply M3** | `dotnet ef database update RequireTaskProjectId --project BE/TaskFlow.DataAccess --startup-project BE/TaskFlow.Api --context MyDbContext` — the guard refuses with `F12 M3: N tasks have no project` if any task still lacks a project (nothing changes then); otherwise one `ALTER` rebuilds `Tasks` (writes to `Tasks` blocked for its duration, seconds on dev data). | `Done.` |
| 8 | **Schema check after M3** | `"SHOW CREATE TABLE Tasks\G SELECT MigrationId FROM __EFMigrationsHistory ORDER BY MigrationId DESC LIMIT 4;" \| docker exec -i TaskFlow.MySql sh -c 'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysql -u root mydb'` | `ProjectId bigint NOT NULL`, `IX_Tasks_ProjectId_IsDeleted_Status`, `FK_Tasks_Projects_ProjectId`; history lists all three migrations |
| 9 | **Restart the API, AutoMigration still off** | In the same shell (`$env:AutoMigration` still `false`): `dotnet run --project BE/TaskFlow.Api`. Nothing is pending, so turning it back on later changes nothing; leave it off for this start. | API listens on http://localhost:5198 |
| 10 | **Smoke checks** | Below. | all pass |

### Smoke checks (step 10)

Sign in through the client (http://localhost:5173) or Swagger (http://localhost:5198/swagger). Dev passwords come from `DevSeed:Password` in `appsettings.Development.json`; do not paste them anywhere.

**Managers must sign in again** (or wait for their next token refresh, at most 15 minutes) before they can create a project: `CreateProjects` (RoleClaim 1018) is added by M1 and only reaches a token when it is issued (§8.4). An old Manager token gets 403 on `POST projects` until then.

1. **Admin sees only Accounts.** Sign in as `admin`: the client lands on Accounts; board, My tasks, reports, team capacity and the bell are hidden. API with Admin's token: `GET api/v1/projects` → `[]`; `GET api/v1/tasks/board` → 400 `Project.Get.NotFound`; `GET api/v1/notifications` → empty list; `GET api/v1/users/accounts` → 200 with every account.
2. **A Manager can create a project.** Sign in again as `manager1`. `POST api/v1/projects` `{ "name": "Smoke A" }` → 200, `myRole` = `Manager`, `memberCount` = 1. Then `POST api/v1/projects/{smokeA}/tasks` `{ "title": "Smoke task" }` → 200 with `projectId` = smokeA.
3. **A member of another project cannot read that task by id.** Sign in as `member1` (a member of Default only, not of Smoke A): `GET api/v1/tasks/{smokeTaskId}` → 400 `Task.Get.NotFound`, and its body is byte-for-byte the body of `GET api/v1/tasks/999999`. `GET api/v1/projects` as `member1` lists Default only.
4. **Old client unchanged for Default members.** As `member1`: the board loads (compat `GET tasks/board` → Default), and opening a Default task works.

Note: the smoke project "Smoke A" stays (F12 has no delete-project endpoint). Its existence makes M2's Down refuse (by design: real project data is never dropped silently), so after step 10 the only rollback is the backup restore.

## Rollback

| If it goes wrong at / after | State | Rollback |
|---|---|---|
| Step 3 (backup) | nothing changed | fix and retry; do not continue without a verified backup |
| Step 4a (M1) fails partway | some new tables may exist; history says M1 not applied | `dotnet ef database update RemoveAdminProjectPermissions …` (same flags) runs M1's Down if M1 is recorded; if not recorded, drop the leftover new tables and `Tasks.ProjectId` by hand (M1's Down SQL) — or restore the backup |
| After M1, before M2 | M1 applied, no data moved | `dotnet ef database update RemoveAdminProjectPermissions --project BE/TaskFlow.DataAccess --startup-project BE/TaskFlow.Api --context MyDbContext` |
| Step 5 (M2) fails | nothing (one transaction, rolled back) | fix the cause, re-run step 5 |
| After M2, numbers wrong at step 6 | Default created and filled | `dotnet ef database update AddProjects …` (same flags) runs M2's Down: refuses if any other project or any later project history exists (`Check constraint 'F12_M2_down_refused_projects_in_use' is violated`, nothing changed) — then restore the backup instead |
| Step 7 (M3) guard refuses | nothing changed | run the report (4c), find the NULL rows, re-run step 5's `UPDATE` (idempotent) or investigate, then re-run step 7 |
| Step 7 `ALTER` fails | nothing changed (atomic DDL) | fix the cause, re-run step 7 |
| After M3 | `ProjectId NOT NULL`, FK, index | `dotnet ef database update BackfillDefaultProject …` (same flags) runs M3's Down (one `ALTER`: drop FK + index, column nullable); continue with M2's Down if needed |
| M3 `ALTER` committed but the history row is missing (process killed) | schema already M3, history says pending; a re-run fails on the duplicate index | `SHOW CREATE TABLE Tasks` must match step 8 exactly; then, with approval, insert the M3 row into `__EFMigrationsHistory` by hand, or run M3's Down SQL by hand and re-run step 7 |
| Anything unclear, or projects already in real use | — | **Restore the backup** (destructive, needs its own approval): stop the API, then<br>`"DROP DATABASE mydb;" \| docker exec -i TaskFlow.MySql sh -c 'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysql -u root'`<br>`docker cp "<backup file>" TaskFlow.MySql:/tmp/mydb-restore.sql`<br>`docker exec TaskFlow.MySql sh -c 'MYSQL_PWD=$MYSQL_ROOT_PASSWORD mysql -u root < /tmp/mydb-restore.sql'`<br>The drop is required: a `--databases` dump recreates only the tables it contains, so `Projects`, `ProjectMembers` and `ProjectHistories` would otherwise survive the restore. Check afterwards (same pattern as step 4b): `SHOW TABLES LIKE 'Project%'` is empty and `__EFMigrationsHistory` ends at `RemoveAdminProjectPermissions`. |

After a successful rollout, drop `$env:AutoMigration` (close the shell). Leaving AutoMigration on afterwards is safe: nothing is pending. Any later data-moving migration should be applied the same way (by name, API stopped) — noted for `/ship setup` (§8.3).
