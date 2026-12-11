# 0011 — Projects, per-project roles, and Admin as account administration only

Status: **Accepted** (user sign-off at Gate A, 2026-12-10, with amendments in the F12 spec). Contract: [f12-roles-and-projects.md](../features/f12-roles-and-projects.md). Amends the CLAUDE.md scope line "one shared board, everyone sees every task", F01's permission table, [ADR 0006](0006-account-administration-and-avatar-storage.md) (Admin scope) and F07's `board` room.

## Context
TaskFlow is one shared board. Permissions are role claims (`RolePolicy`) baked into a JWT that lives up to 15 minutes. Admin holds every task permission. The user has decided (D1–D7, 2026-12-08):
- Admin manages accounts only.
- Work lives in projects.
- Roles are per project.
- A non-member must not be able to tell that a project exists.
- Existing data moves into a project called "Default".

Today there is no row-level visibility at all: `TaskItem` has a single `!IsDeleted` query filter, and every endpoint, including `/me`, the avatar route and the presence hub, is gated on `ViewTasks`.

## Decision
1. **Two levels of authorization.**
   - The *system* level stays in JWT role claims and covers only what is not about a project: `ManageUsers` (Admin) and a new `CreateProjects`.
   - The *project* level is the `ProjectMembers.Role` row. The server reads it from the database on every request and never puts it in a token. A project role change or a member removal therefore takes effect on the next request, with no 15-minute token lag.
2. **The three system role rows stay, with new meanings.**
   - `Admin` (1) = account administration.
   - `Manager` (3) = a normal user who may create projects (`CreateProjects`).
   - `Member` (4) = a normal user.
   - No new role rows, no `UserRoles` rewrite, and the existing change-role endpoint grants or withdraws the capability.
   - Task, report and review permissions leave the token: Admin loses them in PR1, and Manager and Member lose them in PR2.
3. **The project role decides what a member may do in that project.** `ProjectRole.Manager` gets today's Manager task powers (plan, assign anyone, delete, reopen, reports for the whole team, export), plus member administration. `ProjectRole.Member` gets today's Member powers. The mapping is one static table, `ProjectRolePolicies`, kept beside `RolePolicies`.
4. **One central check and a fail-closed query filter.**
   - Service-level check: `IProjectAccessService` resolves "caller → project → role" once per request. Every task-, member- and report-related service method calls it.
   - Query-level filter: `MyDbContext` gains a scoped `IDataScope` (current user id, or an explicit system bypass). `TaskItem`, `TimeEntry` and `Project` get one combined query filter: not deleted, and (system bypass, or the caller is a member of the owning project).
   - A query that forgets the check therefore returns nothing. A Quartz job without the bypass also sees nothing (user 0 has no memberships).
5. **A non-member gets the same answer as a missing row.**
   - On a project-scoped endpoint, a non-member gets exactly the response a nonexistent id gets, byte for byte: today's HTTP **400** with the operation's existing `*.NotFound` code. The status code does not change in F12. A switch to 404 is a separate follow-up (spec §14).
   - Project names are not unique across the system, so a "name taken" reply cannot reveal a project.
   - Pickers list only members of the current project.
6. **Task ids stay global.** The `#id` and the `/tasks/{id}` routes are unchanged. The server derives the project from the task. Only collections take `/projects/{projectId}/…`.
7. **Some person-level rules stay global.** The F02 `InProgress` limit and the F11 daily time cap count across all of a person's projects, because they protect the person. The error text names the limit only, never another project's work.
8. **Additive migration in three steps:**
   - M1 `AddProjects`: creates `Projects` and `ProjectMembers` and adds a nullable `Tasks.ProjectId`.
   - M2 `BackfillDefaultProject`: inserts "Default", copies every Manager and Member user into it with the equivalent role (Admins excluded), and sets `ProjectId` on every task.
   - M3 `RequireTaskProjectId`: makes the column NOT NULL and adds the FK and index.
   - Each step is applied only with its own approval, after a backup and with `AutoMigration=false` (an environment variable), so start-up cannot apply all three at once.
   - M3 is one guard plus one atomic `ALTER TABLE`, so a failure leaves the table either unchanged or fully migrated.

## Consequences
- Every task-related service method gains a project-access call, and every list query is now filtered by a correlated `EXISTS` on `ProjectMembers (ProjectId, UserId)` (unique index). The cost is one index probe per task row on boards that today are small.
- `IgnoreQueryFilters()` on EF Core 9 now drops the membership filter as well as soft delete. Its use is limited to named call sites (history of a deleted task, the overdue job), and each must re-apply the access check explicitly. A test asserts the list of call sites.
- Admin loses `/me`'s `ViewTasks` gate. Profile, avatar and `/me` move to "any authenticated user", so Admin keeps a profile.
- The client must carry a project context. PR3 moves the board, reports and team capacity under `/projects/:projectId/…`. PR2 keeps the old collection routes bound to the Default project so `main` stays usable until PR3 merges.
- A user's role change at system level still lags up to 15 minutes (token lifetime). This only affects `CreateProjects` and `ManageUsers`, not project data.
- Removing a member runs one cascade in that project, writing history for each change:
  - Backlog/Todo held → unassigned
  - InProgress or Review held → back to Todo, unassigned (the reviewer is stepped off)
  - reviewing → stepped off
  - Done → untouched

  Removing or demoting the last Manager is refused. A project orphaned by deactivating its only Manager is recovered by reactivating that user. Admin gets a count only, never project data.

## Alternatives rejected
- **Project permissions as JWT claims (`project:12:PlanTasks`).** These go stale for up to 15 minutes after removal, which is exactly the leak D3 forbids, and the token grows with every project.
- **A new system role "ProjectCreator", or a `User.CanCreateProjects` column.** Both need a migration, a new admin control and a new claim path. The existing Manager row plus the change-role endpoint already gives Admin a switch.
- **Checks in controllers only (no query filter).** One forgotten `if` on one list leaks a whole project. Defence in depth is cheap here.
- **Query filter only (no service check).** A filtered-out row looks like "not found", which is correct, but role-based rules (plan, delete, reopen, manage members) still need the role, so the service check is needed anyway.
- **Per-project task numbers (`TF-12`).** That needs a counter per project, a uniqueness constraint and a concurrency guard, and changes every link and history string. Global ids already give non-members the not-found response.
- **Per-project `InProgress` limit.** Someone in five projects could hold 15 tasks in progress, which defeats F02's purpose (BRS: "silently overload people").
- **403 for non-members.** It confirms the project exists.
- **404 in F12.** It would change the status of every not-found response in the same PR as the scoping. That is kept as a separate follow-up, so F12 changes no existing status code.
- **`ProjectId` denormalised on `TaskHistories`, `TimeEntries` and `TaskNotifications`.** These rows already belong to a task. Copying the column adds a backfill and a consistency rule for no query that needs it, because every read already joins `Tasks`.
