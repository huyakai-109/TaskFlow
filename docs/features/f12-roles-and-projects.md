# F12 — Roles clean-up and multi-project

Status: **Planned — Gate A signed off 2026-12-10**, with the Q1–Q20 recommendations, amended for Q2, Q5, Q7, Q12, Q13 and the migration rollout (§8.3). Decision record: [ADR 0011](../adr/0011-projects-and-per-project-roles.md). User decisions D1–D7 (2026-12-08) are fixed. Concerns are raised as Q-items at the end, never re-decided here.
Checked against `main` at `5cf130b` (2026-12-08).

## 0. What exists today (verified)

| Area | Fact in code | Consequence for F12 |
|---|---|---|
| Permissions | JWT `RolePolicy` claims from `RoleClaims`, seeded by `RoleClaimConfiguration` in positional id blocks: Admin 1–18, Manager 1001–1017, Member 2001–2006. `SeedRole` numbers rows by array position. | Removing a permission from the middle of an array renumbers every later row. `SeedRole` must switch to explicit `(id, permission)` pairs before any row is removed (PR1). |
| Token | Access token is 15 min (`Jwt:ExpirationMinutes`). Refresh **re-reads** `RoleClaims` (`AuthService.Refresh`). | A system-level claim change takes effect within ≤15 min with no forced logout. |
| Gate on everything | `/me`, `/me/*`, `GET /users/{id}/avatar`, `PresenceHub`, `/workflow`, `/notifications` and `/time-entries` are all `ViewTasks`. | Stripping `ViewTasks` from Admin (D1) would take away Admin's own profile. Those routes move to "any authenticated user" (R4). |
| Account list | The client's Accounts page lists from `GET /users` (`ViewTasks`, the assignee-picker source). Lockout state is only on `GET /users/{id}` (`ManageUsers`). | Admin needs an account list of its own (`GET /users/accounts`). |
| Visibility | `TaskItem` has one query filter, `!IsDeleted`. No row-level filter anywhere. The presence hub lets any caller join `task:{anyId}` without checking that the task exists. | Everything in §4. |
| Not-found status | A business failure is HTTP 400 plus `errorCode`, including `Task.Get.NotFound`. The client branches on `errorCode`. | Kept (Q2, amended). D3's "not found, not forbidden" is met by making a non-member's response identical to a missing id's: HTTP 400 + the same `*.NotFound` code. A move to 404 is a separate follow-up (§14). |
| Search | No search endpoint existed (`SearchReq` is scaffold, unused by task code). The topbar search was client-side over loaded board tasks. | `GET projects/{projectId}/tasks/search` (§3, Task search (topbar)), scoped to one project under R15. |
| Activity | No activity endpoint ([ADR 0008](../adr/0008-reports-replace-activity.md) replaced it with Reports). Task history is `GET /tasks/{id}/history`. | History is scoped through its task. |

### Lockout today (F08, `AuthService`, `UserService`, `User`) and the gaps D1 needs

| | Today | Gap → F12 PR1 |
|---|---|---|
| Threshold / duration | Identity lockout, `Security:Lockout:MaxFailedAccessAttempts` = 5, `DefaultLockoutMinutes` = 60 (`appsettings.json`). New accounts have `LockoutEnabled = true`. Login uses `PasswordSignInAsync(..., lockoutOnFailure: true)`. | None. Kept as is. |
| Locked state visible to Admin | `IsLockedOut` is on `UserAdminRes`, returned **only** by `GET /users/{id}` and the account actions. Not in any list. No lock end time, no failed count. | **G1:** a list endpoint `GET /users/accounts` carrying `isLockedOut`, `lockoutEnd` and `accessFailedCount` for every account. |
| Unlock without a password change | Not possible. The only way to clear a lockout is `PUT /users/{id}/password-reset`, which also issues a temporary password, sets `MustChangePassword` and deletes every refresh token. | **G2:** `PUT /users/{id}/unlock`. It clears `LockoutEnd` and `AccessFailedCount` and touches nothing else. Idempotent. |
| Locked user's existing session | `Refresh` checks `DeactivatedAt` and `MustChangePassword`, not lockout. A user already signed in on one device stays signed in while someone else's wrong guesses lock the account. | None. This is the intended Identity behaviour: lockout throttles guessing and does not end sessions (Q15). |
| Manual lock branch | `Login` also calls `SetLockoutEndDateAsync` when `user.AccessFailedCount == max`, which duplicates what `PasswordSignInAsync` already does. | **G3 (check only):** PR1 adds a test that 5 wrong passwords lock the account and that the 6th attempt, even with the right password, is refused as locked. If the duplicate branch turns out to be dead, leave it (not in scope). |
| Account-state oracle | `WillBeLockedOut` / `IsLockedOut` replies are given only for an existing username, while an unknown username always gets `InvalidCredential`. That lets anyone confirm a username exists. | Pre-existing, out of F12's scope. Logged as follow-up Q16. |

## 1. Rules

**System level**
- **R1** System roles: `Admin` (1) = account administration. `Manager` (3) = a normal user who may create projects (`CreateProjects`). `Member` (4) = a normal user. The role rows and `UserRoles` stay unchanged (D4, ADR 0011 §2, Q1).
- **R2** Admin holds `ManageUsers` only. Admin can never read or change anything project-internal: projects, tasks, members, reports, history, time logs, task notifications or presence (D1). This is enforced twice:
  - Admin has no task claims.
  - `IProjectAccessService` grants nothing to a caller whose system role is Admin, even if a membership row exists.
- **R3** Admin's account tooling: list accounts with their lockout state, create, change system role, deactivate and activate, reset password, **unlock**, and remove an avatar (D1, G1, G2).
- **R4** Self-service routes (`/me`, `/me/password`, `/me/avatar`, `/me/summary`) and `/workflow` require only an authenticated caller, with no permission. `GET /users/{id}/avatar` returns the picture only if the caller **is** the user, **or** shares a project with them, **or** holds `ManageUsers`. Otherwise it returns the not-found response (400 + `User.Avatar.NotFound`, as for a missing user today).

**Projects and membership**
- **R5** A project has a name of 1–100 characters (trimmed), an optional description of up to 1000 characters, and a concurrency `Version`. Names are **not unique** across the system (a uniqueness reply would reveal another project). Any duplicate-name check is done only among the caller's own projects, and only as a UI warning (Q11).
- **R6** Only a caller with `CreateProjects` may create a project. The creator becomes its first `Manager` in the same commit (D2).
- **R7** Each `ProjectMembers` row carries one project role: `Manager` (1) or `Member` (2). A person can hold different roles in different projects. A user may appear at most once per project (unique `(ProjectId, UserId)`) (D4).
- **R8** Only a project Manager may add members, change a member's role, remove members and rename the project. Any member may remove **themselves** (leave) (D2).
- **R9** Eligibility to be added: the user exists, is not soft-deleted, is active, and is **not** an Admin. Anyone else gets `Project.Members.UserNotEligible` (one code for every reason, so the picker shows nothing extra).
- **R10** A project always has at least one Manager. Removing, demoting or self-leaving the **last** Manager is refused with `Project.Members.LastManager`. Concurrent membership changes are serialised by bumping `Projects.Version` in the same commit (kit Recipe 14).
- **R11** Removing a member (by a Manager, or by leaving) runs one **removal cascade** over that project's tasks, in the **same commit** as the membership delete. Every automatic change writes history with actor = whoever removed (never null) and reason `"Removed from project"`. Tasks in other projects are untouched. (Q5, amended 2026-12-10.)

  | Removed member is… | Task status | What happens | History rows written (in this order) |
  |---|---|---|---|
  | Holder (assignee) | `Backlog`, `Todo` | Unassigned. | `AssigneeChanged` (3) user → null |
  | Holder | `InProgress` | Moved to `Todo` and unassigned. `InProgress` requires an assignee (`TaskCapacityRule.AssigneeRequiredWhile`), so unassigning alone would break that invariant. | `StatusChanged` (2) InProgress → Todo · `AssigneeChanged` (3) user → null |
  | Holder | `Review` | If the task has a reviewer, that reviewer is stepped off (clears `ReviewerId` and `ReviewCompletedAt`). Then the task moves to `Todo`, unassigned. Leaving it in `Review` would strand it: only the holder can mark Done (ADR 0010), and the reviewer's send-back needs an assignee and consumes **their** capacity, which belongs to someone outside the project. | `ReviewSteppedOff` (10) if there was a reviewer · `StatusChanged` (2) Review → Todo · `AssigneeChanged` (3) user → null |
  | Reviewer | `Review` | Stepped off: `ReviewerId` and `ReviewCompletedAt` cleared. The task stays in `Review` and shows "Needs reviewer". A finished review is withdrawn (the holder needs a new one), as when a Manager steps a reviewer off (ADR 0010 §3). | `ReviewSteppedOff` (10) |
  | Holder or reviewer | `Done` | **Untouched.** No field changes, no history. `Done` is a closed record. `ReopenTasks` puts it back in `Review` with its holder, and the normal F11 rules then apply (a non-member holder cannot be the one marking it Done again, so a Manager sends it back and reassigns it). | none |
  | Author of time entries or history rows | any | Untouched. | none |

  - The two cascade moves (`InProgress → Todo`, `Review → Todo`) are **system edges**, used only by the cascade. They are not added to `TaskTransitions`, so no user can make them.
  - The removed user's F02 capacity token (`Users.ConcurrencyStamp`, ADR 0002) is bumped in the same commit whenever one of their `InProgress` tasks leaves `InProgress`, as every capacity-changing write does today.
  - The cascade sends **no notifications** (the history is the record), in line with Q12. The response lists the affected task ids (§3).
  - Concurrency: the cascade runs in the same retried block that bumps `Projects.Version`. The task rows it changes are written with their own `Version` check, so a concurrent edit of one of them makes the removal retry or fail with `Project.Members.Conflict`. A half-applied cascade is impossible.
- **R12** A user's system role cannot change to `Admin` while they hold any project membership (`User.ChangeRole.HasProjectMemberships`) (Q8).

**Visibility (D3, D5)**
- **R13** A user sees a project, its tasks, history, time entries, members, reports, workload, presence and task notifications **only** while they are a member. There is no "see all projects" for anyone, including Admin and a system Manager.
- **R14** On every project-scoped endpoint, a non-member's request on an existing id returns exactly the response for a **nonexistent** id: same HTTP status (**400**, unchanged, Q2), same `errorCode`, same body, byte for byte. This applies to projects, tasks, time entries, notifications and members.
- **R15** Every list, picker, count, report, search (future) and presence roster includes only rows from projects the caller is a member of. A user picker lists only members of **the current** project.
- **R16** Removal takes effect on the next request (membership is read from the database, never from the token). Open presence connections for that project are dropped (§5.7).

**Tasks inside projects**
- **R17** Every task belongs to exactly one project (`Tasks.ProjectId NOT NULL`). F12 does not move tasks between projects (Q11).
- **R18** Task ids stay global. `#id` and `/tasks/{id}/…` are unchanged. The server derives the project from the task row.
- **R19** The assignee and reviewer must be **active members of the task's project**. A non-member gets the operation's existing assignee- or reviewer-not-found code (not a new code, so it is not an oracle).
- **R20** The F01, F02, F03, F05, F10 and F11 rules are unchanged **inside** a project. Today's `Manager` powers belong to project `Manager`, and today's `Member` powers to project `Member` (permissions matrix §2).
- **R21** Person-level limits stay global (ADR 0011 §7). The F02 `InProgress` limit counts all of the assignee's tasks across every project. The F11 daily time cap counts all of the person's entries. The error text keeps naming the limit only, never other projects' tasks or totals (Q3, Q4).

## 2. Permissions matrix

System role × project role × action. ✔ = allowed, ✖ = refused (403 + `Project.Access.Forbidden` for a member; **NF** = the R14 not-found response for a non-member: 400 + the operation's `*.NotFound` code, identical to a missing id). "Own" = the caller is the subject (assignee / reviewer / entry owner) under the existing F01 and F11 rules.

| Action | Admin (system) | Non-member (any non-Admin) | Project Member | Project Manager |
|---|---|---|---|---|
| Account tooling (list, create, role, deactivate/activate, reset password, unlock, remove avatar) | ✔ | ✖ 403 (policy) | ✖ 403 | ✖ 403 |
| Own profile, password, avatar, `/me/summary` | ✔ | ✔ | ✔ | ✔ |
| Create project | ✖ | ✔ only if system `Manager` (`CreateProjects`) | same | same |
| List *my* projects | ✔ (always empty) | ✔ (own only) | ✔ | ✔ |
| View project, members, board, tasks, history, time entries, workload, presence | ✖ NF | ✖ NF | ✔ | ✔ |
| Rename project | ✖ NF | ✖ NF | ✖ 403 | ✔ |
| Add / remove member, change member role | ✖ NF | ✖ NF | ✖ 403 (leave self ✔) | ✔ (R10 guard) |
| Search candidates to add (§3) | ✖ | ✖ NF | ✖ 403 | ✔ |
| Create task, edit title/description, move (F01 rules) | ✖ NF | ✖ NF | ✔ | ✔ |
| Assign self / unassign self | ✖ NF | ✖ NF | ✔ | ✔ |
| Assign anyone (`AssignAnyone`), set priority and due date (`PlanTasks`) | ✖ NF | ✖ NF | ✖ 403 | ✔ |
| Take / finish / step off review (F11, own rules) | ✖ NF | ✖ NF | ✔ | ✔ (+ step someone off with a reason) |
| Delete task, reopen `Done → Review` | ✖ NF | ✖ NF | ✖ 403 | ✔ |
| Log / edit / delete own time | ✖ NF | ✖ NF | ✔ | ✔ |
| Own scorecard and drill-down in the project | ✖ NF | ✖ NF | ✔ (self only) | ✔ |
| Team report, other member's scorecard, export | ✖ NF | ✖ NF | ✖ 403 | ✔ |
| Bell (notifications) | ✖ (always empty) | only their own projects' rows | ✔ | ✔ |

`ProjectRolePolicies` (Common, beside `RolePolicies`) maps each role to the permissions it has, using the **existing** permission names so the service rules read the same:

| Project role | Permissions |
|---|---|
| Member | `ViewTasks`, `CreateTasks`, `UpdateTasks`, `MoveTasks`, `AssignTasks`, `ReviewTasks` |
| Manager | Member's + `PlanTasks`, `AssignAnyone`, `DeleteTasks`, `ReopenTasks`, `ViewReports`, `ExportReports`, `ManageProjectMembers` (new) |

Service methods that today take `string[] callerPermissions` from the token get them from the `ProjectAccess` instead. Their rules stay the same.

## 3. Endpoints (contract)

Envelope, `TrimData`, the try/catch convention and `[Authorize]` (class level) are as in every controller today. **NF** = the existing not-found response: `BadRequest(response)` with the operation's `*.NotFound` code, the same for a missing id and a non-member (Q2; no status change). **403** = `Project.Access.Forbidden`. New message classes: `ProjectControllerMS` and additions to `UserControllerMS`.

### PR1 — account administration

| Verb | Route | Auth | Request | Response | Codes |
|---|---|---|---|---|---|
| GET | `users/accounts` | `ManageUsers` | — | `ResultRes<UserAdminRes[]>` ordered by `userName` | `User.Accounts.Exception` |
| PUT | `users/{id}/unlock` | `ManageUsers` | — | `ResultRes<UserAdminRes>` | `User.Unlock.NotFound`, `.Conflict`, `.Exception` |
| GET/PUT/DELETE | `me`, `me/password`, `me/avatar`, `me/summary` | authenticated (was `ViewTasks`) | unchanged | unchanged | unchanged |
| GET | `users/{id}/avatar` | authenticated (was `ViewTasks`). PR2 adds the R4 visibility rule | unchanged | unchanged | `User.Avatar.NotFound` |
| GET | `workflow` | authenticated | unchanged | unchanged | — |

`UserAdminRes` gains two fields (additive): `lockoutEnd: string | null` (ISO-8601 UTC, null when not locked) and `accessFailedCount: number`. `isLockedOut` stays.
Unlock: `SetLockoutEndDateAsync(null)` + `ResetAccessFailedCountAsync`. It does not change the password, `MustChangePassword`, refresh tokens or `SecurityStamp`. It is idempotent on an unlocked account. Unlocking an Admin is allowed.

### PR2 — projects and membership

| Verb | Route | Who | Request | Response |
|---|---|---|---|---|
| GET | `projects` | authenticated | — | `ResultRes<ProjectListItemRes[]>`, only projects the caller belongs to, ordered by name |
| POST | `projects` | `CreateProjects` (policy) | `{ name: string(1..100), description?: string(..1000) }` | `ResultRes<ProjectRes>` |
| GET | `projects/{projectId}` | member | — | `ResultRes<ProjectRes>` |
| PUT | `projects/{projectId}` | project Manager | `{ name, description?, version: Guid }` | `ResultRes<ProjectRes>` |
| GET | `projects/{projectId}/members` | member | — | `ResultRes<ProjectMemberRes[]>` |
| GET | `projects/{projectId}/member-candidates?keyword=` | project Manager | `keyword` 2..50 | `ResultRes<ProjectMemberCandidateRes[]>`, at most 20: active, non-Admin, not yet a member, matching `userName`/`displayName` prefix (Q9) |
| POST | `projects/{projectId}/members` | project Manager | `{ userId: long, role: "Manager"\|"Member", version: Guid }` | `ResultRes<ProjectMemberRes>` |
| PUT | `projects/{projectId}/members/{userId}/role` | project Manager | `{ role, version }` | `ResultRes<ProjectMemberRes>` |
| DELETE | `projects/{projectId}/members/{userId}?version=` | project Manager, or the member themselves | — | `ResultRes<ProjectMemberRemovedRes>` |

Shapes:
```
ProjectListItemRes { id, name, description, myRole: "Manager"|"Member", memberCount, openTaskCount, createdAt }
ProjectRes        { id, name, description, version, myRole, myPermissions: string[], memberCount, createdAt }
ProjectMemberRes  { userId, userName, displayName, avatarUrl, role, isActive, addedAt }
ProjectMemberRemovedRes { unassignedTaskIds: long[], returnedToTodoTaskIds: long[], steppedOffReviewTaskIds: long[], projectVersion }
ProjectMemberCandidateRes { id, userName, displayName, avatarUrl }   // amended after PR2 Gate D2 review: no role or account state; the client shows displayName ?? userName (two people can share a display name)
```
`myPermissions` replaces the token's permission strings for client gating inside a project (PR3).

Codes (`ProjectControllerMS`):
- `Project.Get.NotFound`
- `Project.Create.Exception`
- `Project.Update.NotFound` · `.Conflict` · `.Exception`
- `Project.Members.NotFound` (project) · `.MemberNotFound` · `.UserNotEligible` · `.AlreadyMember` · `.LastManager` · `.Conflict` · `.Exception`
- `Project.Access.Forbidden`

Shape errors use the model-state envelope as today.

### PR2 — task collections become project-scoped

| Verb | New route | Replaces | Notes |
|---|---|---|---|
| GET | `projects/{projectId}/tasks/board` | `tasks/board` | same `BoardRes` |
| GET | `projects/{projectId}/tasks` | `tasks` (board-adjacent lists, overdue page) | same filters |
| POST | `projects/{projectId}/tasks` | `tasks` | same body. New code `Task.Create.ProjectNotFound` (NF). New code `Task.Create.Conflict` (400, also on the compat route; amended after PR2 Gate D2): the assignee's concurrency token moved on every retry (R19 re-check, §4.5) |
| GET | `projects/{projectId}/workload` | `users/workload` | per-project counts, members only |
| GET | `projects/{projectId}/reports/scorecard` · `/team` · `/tasks` · `/export` | `reports/*` | `userId` must be a member of the project, otherwise the existing `*.UserNotFound` |

Cross-project (aggregate over the caller's projects, Q-free by R15):
- `GET tasks` stays and becomes "tasks in any project I belong to". It gains an optional `projectId` filter. It feeds **My tasks** and the review queue.
- `GET notifications` / `PUT notifications/{id}/read` / `PUT notifications/read-all` keep their routes. Rows are filtered by membership, and `read-all` marks only visible rows.

### Task search (topbar)

Added 2026-12-12 for the topbar "Search or jump to..." box. Project-scoped, read-only, no schema change.

`GET api/v{version}/projects/{projectId:long}/tasks/search?q=&limit=` on `TasksController`, beside `GET projects/{projectId}/tasks`.

| | |
|---|---|
| Permission | `ViewTasks`, checked in the service after project access, exactly as `GET projects/{projectId}/tasks`. |
| Non-member, Admin, missing project | HTTP 400 `Project.Get.NotFound`, byte-identical to a missing id (R14, Q2 amended). Not 403: Admin is in no project (R9) and gets what a non-member gets. `Project.Access.Forbidden` (403) applies only to a member lacking `ViewTasks`. |
| R15 | Only this project's tasks are ever searched, by title or by id. A `#id` of another project's task returns nothing. Soft-deleted tasks are excluded (query filter). |
| `q` | Required, trimmed, 1-100 characters. `#123` or all digits: the task with that id (in this project) plus titles containing the digits. Anything else: case-insensitive title "contains" (MySQL collation). `%` and `_` are literals. |
| `limit` | Optional, default 10, 1-20. |
| Order | Exact id match, then title starts-with, then the rest. Ties: most recently updated, then highest id. |
| Response | `ResultRes<List<TaskSearchItemRes>>`: `id`, `title`, `status`, `priority`, `assignee` (`{id, userName}` or null, the same `AssigneeRes` as the cards; there is no display name on `User`), `dueDate`, `isOverdue`. No paging envelope. |
| Errors (HTTP 400, envelope) | `Task.Search.QueryRequired` (missing, empty or blank `q`), `Task.Search.QueryTooLong` (> 100), `Task.Search.InvalidLimit` (not 1-20), `Task.Search.Exception` (500). These are service codes, not `Request.Validation.Failed`, so the client can branch on them. |

Id-based routes are unchanged (`tasks/{id}`, `/status`, `/reopen`, `/priority`, `/due-date`, `/assignee`, `/take-review`, `/finish-review`, `/step-off-review`, DELETE, `/history`, `/time-entries`, `/time-summary`). The task's project is checked, and a non-member gets the operation's existing `*.NotFound` response (400), identical to a missing task.

Additive response fields:
- `projectId` on `TaskDetailRes`, `TaskSummaryRes`, `BoardCardRes` and `NotificationRes`.
- `projectName` on `TaskSummaryRes` (from `GET tasks` only) and on `NotificationRes`.

**Compatibility, PR2 → PR3 only (Q13).** The old collection routes `tasks/board`, `POST tasks`, `users`, `users/workload` and `reports/*` stay, bound to the Default project and go through the same `ForProject(Default)` check. A caller who is **not a member of Default** gets the not-found response of that operation (or an empty list where the new route would return an empty list), exactly as for any other project they are not in. They are in the leak matrix (§9). PR3 deletes them.

## 4. Authorization design

### 4.1 One central check (service layer)

```
IProjectAccessService (BusinessLogic, scoped)
  Task<ProjectAccess?> ForProject(long projectId, long userId)
  Task<ProjectAccess?> ForTask(long taskId, long userId, bool includeDeleted = false)
ProjectAccess { ProjectId, Role, Permissions: string[] }  // from ProjectRolePolicies
```
- One query (`ProjectMembers` join `Projects`, plus `Tasks` for `ForTask`), cached per request in the scoped instance. It returns `null` when the caller is not a member, the project or task is missing or deleted, or the caller's system role is Admin (R2). **`null` always becomes the operation's `NotFound` code**, never a separate "forbidden" code.
- Every service method that touches a project-owned row starts with `ForProject` or `ForTask`, then uses `access.Permissions` where `callerPermissions` came from the token before. Controllers stop reading `RolePolicy` claims for project work.
- Project-role 403s (`Project.Access.Forbidden`) come only **after** membership is established.

### 4.2 Query-level scoping (fails closed)

- `IDataScope` interface in DataAccess, scoped, with members `long? UserId` and `bool IsSystem`.
  - Implemented in Api from `IHttpContextAccessor`, the same source `UnitOfWork` already uses for audit stamps.
  - Quartz jobs set `IsSystem = true` explicitly inside the scope they create.
- `MyDbContext` takes `IDataScope` and declares one combined filter per entity. EF Core 9 allows one filter per entity, so soft delete and membership go in the same expression:
  - `TaskItem`: `!IsDeleted && (scope.IsSystem || ProjectMembers.Any(pm => pm.ProjectId == t.ProjectId && pm.UserId == scope.UserId))`
  - `TimeEntry`: `!IsDeleted && (scope.IsSystem || exists Task t where t.Id == e.TaskId and the membership holds)`
  - `Project`: `!IsDeleted && (scope.IsSystem || exists membership)`
- `TaskHistory` and `TaskNotification` keep no filter. They are read only through services that join `Tasks` (filtered). The leak tests in §9 cover both.
- Admin is excluded in 4.1. The filter also yields nothing for Admin, who has no memberships.
- A `UserId` of 0 or null that is not `IsSystem` matches nothing. A job that forgets to declare itself sees no tasks, and does nothing, rather than leaking.
- **`IgnoreQueryFilters()`** now also drops membership. It is allowed only at named call sites, each of which re-checks access through 4.1:
  - the history of a deleted task (F04, `ForTask(…, includeDeleted: true)`)
  - the overdue scan (system)
  - the migration verification queries

  A test fails if the code contains any other call site (it counts `IgnoreQueryFilters(` across `BusinessLogic`/`Repositories` against an allow-list).

### 4.3 IDOR rules

| Id in the request | Check | Non-member result |
|---|---|---|
| `tasks/{id}` (any action) | `ForTask(id)` | NF `Task.<Op>.NotFound` |
| `tasks/{taskId}/time-entries/{id}` | `ForTask(taskId)`, **and** the entry's `TaskId == taskId` | NF `TimeEntry.<Op>.NotFound` |
| `notifications/{id}/read` | `RecipientUserId == caller` (today) **and** the notification's task is visible | NF `Notification.MarkRead.NotFound` (same as today for someone else's row) |
| `projects/{projectId}/…` | `ForProject` | NF `Project.*.NotFound` |
| `assigneeId` / `userId` in a body or query | target is an active member of the same project | the operation's existing `*NotFound` user code |
| presence `task:{id}` / `board:{projectId}` | `ForTask` / `ForProject` at `Join` | `HubException("Presence.Join.NotFound")`, same as a bad id |
| `users/{id}/avatar` | R4 | NF `User.Avatar.NotFound` |

### 4.4 Cross-project behaviour (a user in A and B)

| Surface | Aggregate or per project | Why |
|---|---|---|
| My tasks (`GET tasks`, `/me/summary`) | **Aggregate** over my projects, each row tagged with its project | It is the person's own work. Splitting it hides overload, and nothing leaks because every row is theirs. |
| Review queue | Aggregate, with a project filter | Same reason. |
| Bell | **Aggregate**, project name on each row. Rows from a project I have left are hidden. | One inbox per person. Rows from a left project would leak titles. |
| Capacity limit (F02) | **Global** per person (R21) | Protects the person. A per-project limit multiplies with the number of projects. |
| Team capacity page | **Per project** (members and that project's counts) | It is a Manager's planning view of one team. Counts from other projects are not theirs to see. Side effect: a member can show 2 in progress here and still be refused a 3rd move. The refusal text says the limit was reached "across their work" (Q3). |
| Reports (F09) | **Per project** | They are a Manager's tool, scoped like the team. A cross-project personal report is deferred (Q17). |
| Search | `projects/{id}/tasks/search` queries only the filtered `TaskItem` set of one project (§3). | R15 |
| Presence | Per project (`board:{projectId}`), per task (`task:{id}`) | §5.7 |

### 4.5 Other decisions
- **Numbering:** global `#id` (ADR 0011 §6). Gaps in the id sequence reveal only that other activity exists, never what it is.
- **Assignee eligibility:** R19. Task create and assign check membership inside the same retried block as the capacity token (F02 Recipe 14), so a concurrent removal cannot slip between the check and the write. Membership removal bumps `Projects.Version`, which forces a retry.
- **Member removal:** the R11 cascade. Last Manager: R10.
- **Deactivated sole Manager (orphaned project):**
  - Deactivation does not touch memberships, so the project keeps its Manager row. Members keep working on tasks (all Member rights still work), but nobody can add, remove or re-role members, rename the project, plan, delete or reopen until a Manager is active again.
  - **Recovery = Admin reactivates that user** (`PUT users/{id}/activate`). Their Manager row was never removed, so the project is fully managed again on their next sign-in. The reactivated Manager can then promote someone else and, if wanted, leave.
  - There is **no Admin back door** into project data (D1). Admin never sees project names, members or tasks; it only sees a count.
  - The count comes from `UserAdminRes` gaining `soleManagerOfProjectCount: number` (on `GET users/accounts`, `GET users/{id}` and the deactivate/activate responses). It counts the non-deleted projects where this user holds a Manager row and **no other active Manager** exists (another Manager who is deactivated or deleted does not count), whatever this user's own state. The question it answers is "nobody can manage this project". Example: project P has Managers X and Y, Y is deactivated; X's count includes P, and deactivating X leaves P orphaned. *(Amended after PR2 Gate A.)* The R10 last-Manager guard stays row-based: it counts Manager rows regardless of active state. The count is the only project information Admin gets. It exposes no names or ids. (Q7)

## 5. Impact analysis

| Feature / surface | What changes | What leaks if forgotten | How scoping is enforced |
|---|---|---|---|
| **F01 workflow** (`TaskService.Move/Reopen/Update/Delete/…`) | `ForTask` first. Permissions come from `ProjectAccess`. Transition table unchanged. | Moving or editing another project's task by id. | 4.1 + 4.2 (the task load returns null → NotFound) |
| **F02 capacity** | Count stays global (R21). Assignee must be a member (R19). Message unchanged (limit only). | Assigning a non-member, which hands them a task in a project they cannot see. Message naming other-project tasks. | R19 check inside the retried block. The count query runs **as system** (`IgnoreQueryFilters` allow-listed) and returns only a number. |
| **F03 / F10 sorting, read models** | Board and list queries add `ProjectId == x`. New index `(ProjectId, IsDeleted, Status)`. Sort code unchanged. | A board without the project filter shows every project the caller belongs to. | Route requires `projectId`. The filter covers the rest. |
| **F04 history** | Read via `ForTask(includeDeleted)`. New reason text for R11 events. Optional `ProjectHistories` table (Q10). | History of a task in another project, including deleted tasks (which bypass the filter). | Allow-listed `IgnoreQueryFilters` + explicit `ForTask` |
| **F05 overdue scan job** | Declares `IsSystem` in its scope. Logic unchanged; it scans every project. | Without the flag it silently flags nothing (fails closed). No leak, but a broken feature. | Job test: the scan flags tasks in two projects. |
| **F06 notifications** | List, count and read-all join `Tasks` (filtered), so rows from left projects disappear. Read by id → NF when invisible. Rows gain `projectId`/`projectName`. Creation unchanged (recipients are always members, because R11 unassigns on removal). | Titles of tasks in a project the user left. The unread count including them. | Join to the filtered `Tasks` |
| **F07 presence** | Room `board` → `board:{projectId}`. `Join` checks `ForProject`/`ForTask` (today `task:{id}` has no check). On removal, `IUserPresenceNotifier.NotifyProjectAccessRevoked(userId, projectId)` aborts that user's connections. The client reconnects and rejoins only scopes it can still access. Hub gate: authenticated (no `ViewTasks`). | Viewer names on another project's board or task. Holding a room after removal. | Check at `Join` + abort on removal |
| **F08 accounts** | Admin list + unlock (G1, G2). Admin strip. R12 on change role. Deactivate reports sole-Manager count. Dev seed adds its users to Default. | Admin reading tasks with a pre-PR1 token for ≤15 min (§8.4). | Claims + R2 |
| **F09 reports** | Routes under `projects/{projectId}`. Every query adds `ProjectId`. `userId` must be a member. Export file name includes the project name. | Team metrics over all projects. Scorecard of a non-member. | 4.1 + route |
| **F11 review / time log** | Reviewer must be a member (R19). Time entries via `ForTask`, and the entry must belong to `taskId`. Daily cap global (R21). Removed member's entries stay. | Logging time on, or reading, entries of another project's task. Entry-id IDOR across tasks. | 4.1, 4.3, filter on `TimeEntry` |
| **User directory / pickers** (`GET users`) | Pickers use `projects/{id}/members`. `GET users` becomes a compat route (Default only) and is removed in PR3. Add-member uses `member-candidates`. | The full user list, roles and active flags to every user. | Route change |
| **Search** | `projects/{id}/tasks/search` (§3): one project, via `ForProject` + `ViewTasks`. | Another project's tasks found by title or id. | Route + filter |
| **Team capacity page** (`users/workload`) | `projects/{id}/workload`, members only, project counts only. | Workload of people outside my projects. | Route + filter |
| **My tasks** | `GET tasks` aggregate across my projects + `projectName`. `/me/summary` counts only tasks in my projects. | Counts from left projects (assignee rows left in Review/Done after removal, R11c). | Filter |
| **Profile, avatar** | Authenticated. Avatar visible per R4. | Avatars and existence of arbitrary user ids. | R4 |
| **Client permission gating** | Today it uses token permission strings (`useHasPermission`). Inside a project, PR3 uses `ProjectRes.myPermissions`. System gates (`ManageUsers`, `CreateProjects`) stay on the token. | UI showing actions the server refuses (presentation only, not a leak). | PR3 |

## 6. History and notification shapes

- **No new `TaskHistoryEvent` values.** The R11 cascade writes only existing events: `AssigneeChanged` (3: from = user id, to = null), `StatusChanged` (2: from = `InProgress`/`Review`, to = `Todo`) and `ReviewSteppedOff` (10: from = reviewer id). Every row has `Reason = "Removed from project"` and actor = the remover (never null: a removal is always done by a person). `Done` tasks get no rows.
- **`ProjectHistories` (Q10, recommended in PR2, write-only).** Append-only. Columns: `ProjectId`, `Event` (`Created` 1, `Renamed` 2, `MemberAdded` 3, `MemberRemoved` 4, `MemberRoleChanged` 5, `MemberLeft` 6), `ActorUserId`, `SubjectUserId?`, `FromValue?`, `ToValue?`, audit columns. Rows are written in the same commit as the change. No read endpoint in F12. A `Created` row stores the project name in `ToValue` (M2's backfill row and the create-project endpoint alike; amended after PR2 Gate C). Only `Renamed` is recorded for a project edit: a description-only change writes no `ProjectHistories` row (amended after PR2 Gate D2).
- **No new `TaskNotificationEvent`.** Being added to a project produces no bell row, because `TaskNotifications.TaskId` is NOT NULL and the project simply appears in the switcher (Q12). `NotificationRes` gains `projectId`, `projectName`.

## 7. Data model

```
Projects        Id bigint PK AI · Name varchar(100) NOT NULL · Description varchar(1000) NULL
                Version char(36) NOT NULL (concurrency) · IsDeleted bit NOT NULL default 0 · audit (BaseEntity)
ProjectMembers  Id bigint PK AI · ProjectId bigint NOT NULL FK→Projects RESTRICT · UserId bigint NOT NULL FK→Users RESTRICT
                Role int NOT NULL (1 Manager, 2 Member) · audit
                UX_ProjectMembers_ProjectId_UserId (unique) · IX_ProjectMembers_UserId_ProjectId
Tasks           + ProjectId bigint NOT NULL FK→Projects RESTRICT · IX_Tasks_ProjectId_IsDeleted_Status
ProjectHistories (Q10) Id · ProjectId FK · Event int · ActorUserId bigint NULL · SubjectUserId bigint NULL
                FromValue varchar(100) NULL · ToValue varchar(100) NULL · audit · IX_ProjectHistories_ProjectId_Id
```
`ProjectRole` and `ProjectHistoryEvent` enums go in `TaskFlow.Common/Enums`. `Project` implements `IIsDeletedEntity` (the filter is in place now, so a future delete is soft). F12 has no endpoint that deletes a project.
`TaskHistories`, `TimeEntries` and `TaskNotifications` get **no** `ProjectId`: they reach the project through `TaskId` (ADR 0011, alternatives).

## 8. Migration plan (`MyDbContext` only; `QuartzContext` untouched)

Each migration below is a separate file and needs **its own apply approval** (workflow §3). Generating and reading them needs none.

### 8.1 PR1 — `RemoveAdminProjectPermissions`
- `RoleClaimConfiguration.SeedRole` switches to explicit `(id, permission)` pairs. This is a code-only change: the model snapshot is unchanged, because the ids are the same.
- `RolePolicies.Admin.AllowedPermissions` = `[ManageUsers]` with id **15** kept.
- `DeleteData` on `RoleClaims` ids **1–14, 16–18** (Members.\*, ManageReports, all Tasks.\*, ViewReports, ExportReports, ReviewTasks).
- `Down` re-inserts them with the same ids and values.
- Manager (1001–1017) and Member (2001–2006) are **unchanged** in PR1.

### 8.2 PR2 — three schema steps plus claims
| # | Migration | What | MySQL 8.4 cost | Down |
|---|---|---|---|---|
| M1 | `AddProjects` | Create `Projects`, `ProjectMembers` (+ `ProjectHistories` if Q10). `ALTER TABLE Tasks ADD ProjectId bigint NULL` (no FK, no index yet). Insert RoleClaim **1018** `CreateProjects` for Manager. | New tables. The column add is `INSTANT` (nullable, appended). | Drop the column and the tables, delete 1018 |
| M2 | `BackfillDefaultProject` | `migrationBuilder.Sql`, idempotent, only **if** any task or any Manager/Member user exists (Q18): insert `Projects` "Default" (`CreatedBy = 0`, UTC now, new `Version`). Insert `ProjectMembers` for every non-deleted user whose role is Manager (3) → `Manager`, or Member (4) → `Member`, **including deactivated** users. Users whose lowest role is Admin (1) are excluded (D6). Run `UPDATE Tasks SET ProjectId = <Default> WHERE ProjectId IS NULL`, **including soft-deleted tasks**. Write one `ProjectHistories` `Created` row (actor null = system). | Row updates on `Tasks`, one statement, sized by the table | `UPDATE Tasks SET ProjectId = NULL`, then delete Default's members, histories and the project |
| M3 | `RequireTaskProjectId` | (1) **Guard**: a temporary procedure raises `SIGNAL SQLSTATE '45000'` ("F12 M3: N tasks have no project") if any `Tasks.ProjectId IS NULL` row exists, **including soft-deleted rows**. Then the procedure is dropped. `SIGNAL` only works inside a stored program, hence the procedure. (2) **One single `ALTER TABLE Tasks` statement**, hand-written in `migrationBuilder.Sql`, that does `MODIFY ProjectId bigint NOT NULL`, `ADD INDEX IX_Tasks_ProjectId_IsDeleted_Status`, `ADD CONSTRAINT FK_Tasks_Projects_ProjectId … ON DELETE RESTRICT`. The model snapshot still describes the same result. | **Table rebuild** of `Tasks` (`ALGORITHM=COPY`, required for NOT NULL + FK with checks on). Seconds on today's dev data, with writes to `Tasks` blocked meanwhile. Strict mode would also refuse the `MODIFY` on a NULL, so the guard is a clearer second safety. | One `ALTER TABLE` that drops the FK and index and makes the column nullable |

Claims for Manager and Member (1001–1017, 2001–2006) are **not** deleted in PR2: the old client still gates its navigation on them (Q13). PR3 adds `RemoveLegacyTaskClaims` (`DeleteData` 1001–1017, 2001–2006; `Down` re-inserts them), together with the client switch.

### 8.3 Applying the PR2 migrations (rollout)

**Why AutoMigration has to be off.** `Program.cs` calls `app.RunMigration()` after `builder.Build()` whenever `AutoMigration` is true (it is, in `appsettings.json`). One API start would apply M1, M2 and M3 in a row, with no pause for the count check. `dotnet ef database update` builds the host but stops before `RunMigration`, so it can apply one migration at a time.

**Decision: AutoMigration is off for this rollout, through an environment variable. Nothing is split across releases.** There is no deployment target yet (CLAUDE.md "Deployment": TBD), so a "release" here means a local database. Splitting the three steps across three merged PRs would leave `main` with a nullable `ProjectId` and a half-built feature for days. Instead PR2 ships all three, and the person applying them runs them one at a time:
- `AutoMigration=false` is set as a process environment variable for every API run until M3 is in. `appsettings.json` is not edited, and the setting reverts on its own when the variable is dropped.
- When `/ship setup` defines a real target later, its migration step must do the same (apply by name, never at start-up) for any data-moving migration. This is noted for `/ship setup`.

**Steps for `mydb`** (each numbered step that writes needs its own approval; stop at the first surprise):

| # | Step | Command / check | Gate to continue |
|---|---|---|---|
| 0 | Stop the API. Keep it stopped, or only start it with `AutoMigration=false`, until step 8. | — | no API process holds the database |
| 1 | **Backup** | `docker exec <mysql container> sh -c 'mysqldump --single-transaction --routines --databases mydb' > <backup file>`. The password comes from the container environment, never typed into a command or saved in a file. Check that the file is non-empty and ends with `-- Dump completed`. | backup exists |
| 2 | **Apply M1** | `dotnet ef database update AddProjects --project BE/TaskFlow.DataAccess --startup-project BE/TaskFlow.Api --context MyDbContext` | `Projects`, `ProjectMembers`(, `ProjectHistories`) exist; `Tasks.ProjectId` is nullable and all NULL; RoleClaim 1018 present |
| 3 | **Pre-backfill count report** (read-only SQL, kept in the PR as `docs/features/f12-backfill-report.sql`) | tasks total / soft-deleted / with NULL `ProjectId`; non-deleted users by role (Manager, Member, Admin), active vs deactivated; tasks whose `AssigneeId` or `ReviewerId` is an Admin (Q6) | the user reads the numbers and approves M2 |
| 4 | **Apply M2** | `dotnet ef database update BackfillDefaultProject …` (same flags). M2 is DML only (INSERT/UPDATE), so EF runs it in **one transaction**: it applies fully or not at all. | — |
| 5 | **Post-backfill check** (same report) | one Default project; member count = Managers + Members from step 3; Admin members = 0; `Tasks.ProjectId IS NULL` = 0; tasks in Default = tasks total from step 3 | every number matches step 3, otherwise stop and restore |
| 6 | **Apply M3** | `dotnet ef database update RequireTaskProjectId …` | the guard passes and the `ALTER` completes |
| 7 | **Schema check** | `SHOW CREATE TABLE Tasks`: `ProjectId bigint NOT NULL`, the FK and the index present; `__EFMigrationsHistory` lists all three | — |
| 8 | Start the API normally | AutoMigration can be back on now: nothing is pending | board loads for a Default member |

**`mydb_test`**: `DatabaseFixture` is the single migrator and always migrates to the latest. It is a scratch database that the fixture cleans, and on a clean database M2 inserts nothing (Q18). Step-by-step does not apply there. Running the PR2 test suite is applying M1–M3 to `mydb_test`, so that run needs its own approval. Fixtures create their own projects. The step 1 backup is not needed for `mydb_test`.

**If a step fails partway.** MySQL DDL is not transactional: each DDL statement commits on its own, and a migration that holds several DDL statements can stop between them. EF writes the `__EFMigrationsHistory` row only after the whole migration succeeds.

| Fails in | State left behind | Recovery |
|---|---|---|
| M1 (several `CREATE TABLE` + one `ALTER`) | some new tables may exist; history says M1 not applied | drop whichever of `ProjectHistories`, `ProjectMembers`, `Projects` exist and `Tasks.ProjectId` if added (the M1 `Down` SQL, run by hand), then re-run M1. Or restore the step 1 backup. Nothing in old tables changed. |
| M2 | nothing (one transaction, rolled back) | fix the cause, re-run M2 |
| M3 guard | nothing changed; the procedure may remain | M3 starts with `DROP PROCEDURE IF EXISTS`, so a re-run is clean. Find the NULL rows with the step 3 report, fix them (re-running M2's `UPDATE` is idempotent), then re-run M3 |
| M3 `ALTER` | nothing changed: one InnoDB `ALTER` statement is **atomic** on MySQL 8 (atomic DDL), so it either fully applies or leaves the table as it was | fix the cause, re-run M3 |
| After the M3 `ALTER` commits but before EF writes the history row (process killed, connection lost) | schema already NOT NULL with FK and index, but history says M3 is pending; a re-run fails on "Duplicate key name" | check with `SHOW CREATE TABLE Tasks` that the schema matches M3 exactly, then either insert the M3 row into `__EFMigrationsHistory` by hand (with approval) or run M3's `Down` SQL by hand and re-run M3 |
| Anything unclear | — | restore the step 1 backup (`docker exec -i <mysql container> sh -c 'mysql' < <backup file>`), and start again from step 2 |

This is why M3 is one guard plus **one** `ALTER` statement rather than the three statements EF would generate. With three, a failure on the FK after the `MODIFY` had committed would leave a half-migrated table that a re-run cannot handle.

**Rollback** (after success): `dotnet ef database update <migration before M1> …` runs M3 → M2 → M1 `Down` in reverse. If real projects were created after the rollout, rolling back past M1 drops them, so restore the backup instead. PR1's migration rolls back on its own.

### 8.4 Token effect ("token ≤ 15 min")
- **After PR1 is applied**, an Admin access token issued earlier still carries the task claims until it expires (≤15 min). Until PR2 lands, that Admin could still read and change tasks in that window. The next refresh re-reads `RoleClaims` and drops them. Mitigation, if wanted: apply PR1's migration when no Admin is signed in, or ask Admins to sign out and back in. No forced revocation exists (ADR 0006 dropped the deny-list).
- **After PR2**, project rights do not depend on the token at all (R16), so there is no lag on removal or role change.
- **System role change** (Member ↔ Manager) lags ≤15 min for `CreateProjects`. That is acceptable: it is not project data.
- **PR3** removes the legacy claims. Old tokens keep them ≤15 min, and the server no longer checks them.

## 9. PR split, verification, leak tests

### PR1 — role and permission clean-up + Admin tooling (`feature/f12-pr1-admin-roles`)
- **In:** `SeedRole` explicit ids. Admin claims → `ManageUsers` only, plus the migration. Self-service, avatar, workflow and presence-hub gates move from `ViewTasks` to authenticated. `GET users/accounts`. `PUT users/{id}/unlock`. The `lockoutEnd`/`accessFailedCount` fields. Tests G1–G3. **Minimal client** (Q14):
  - the Accounts page lists from `users/accounts`
  - a "Locked" badge with its end time and an **Unlock** action
  - an Admin with no task claims lands on `/accounts`, and the board, My tasks, reports, team capacity and bell are hidden (navigation is already permission-gated)
- **Must not change:** any task, report, notification or time-entry service logic. Manager and Member claims. Response shapes other than the two additive fields.
- **Verify:** build, `dotnet test`, client typecheck/lint/test. Exercise as Admin: list shows lockout, unlock works, `GET tasks/board` → 403, `/me` → 200. As Member: unchanged.

### PR2 — projects, membership, scoping (backend) (`feature/f12-pr2-projects`)
- **In:**
  - entities, configurations, M1–M3
  - `IDataScope` + combined filters
  - `IProjectAccessService`, `ProjectRolePolicies`
  - `ProjectsController` / `ProjectService`
  - every service in §5 rewired through 4.1
  - presence rooms, the R11 removal cascade, R12, the Dev seed adding its users to Default
  - `soleManagerOfProjectCount` on `UserAdminRes` (§4.5)
  - the read-only backfill report `docs/features/f12-backfill-report.sql` (§8.3)
  - compat routes (Q13), `ProjectHistories` (Q10)
  - the `IgnoreQueryFilters` allow-list test
- **Must not change:**
  - F01 transitions, F02 counting, F03/F10 sort keys, F05 scan logic or F11 rules inside a project
  - existing error-code strings and HTTP statuses (Q2: not-found stays 400)
  - the client
  - `QuartzContext`
  - Manager and Member claims
- **Verify:** build, the full backend test suite on `mydb_test` (approval), plus the leak matrix below as automated tests, plus the migration rehearsal on a copy of `mydb` (§8.3 counts before and after).

### PR3 — UI (`feature/f12-pr3-projects-ui`), after the visual mock is approved
- **In:**
  - project switcher, Projects page, Create project dialog, Project settings → Members
  - the Admin orphaned-project wording on Accounts (§11)
  - routes `/projects/:projectId/{board,overdue,team-capacity,reports/*}`
  - per-project gating via `myPermissions`, project tags on My tasks and the bell
  - empty states
  - presence on `board:{projectId}`
  - deletion of the compat routes and `RemoveLegacyTaskClaims` (Q13)
- **Must not change:** the server rules, endpoints other than the compat-route deletion, and the design tokens.
- **Verify:** typecheck, lint, Vitest, build. A browser walk-through as Admin, as a Manager in A + Member in B, and as a user with no project.

### Merge order
PR1 → PR2 → PR3, each merged only after the previous one is on `main`. PR2 and PR3 may be **developed** in parallel once the §3 contract is signed. PR3 merges only after PR2 has had its migrations applied to a backed-up `mydb`. `main` stays usable between merges: after PR1, Admin uses Accounts; after PR2, the old client works against Default through the compat routes.

### Leak-test matrix (PR2, automated; fixture: projects A and B, `mA` Member of A only, `MA` Manager of A, `mB` Member of B, `admin`, `xA` removed from A, `n0` a non-Admin user who is not in Default; NF = the not-found response, 400 + `*.NotFound`, compared byte for byte with the response for id 999999)

| Endpoint | `mB` (non-member) | `admin` | `xA` (removed) | `mA` |
|---|---|---|---|---|
| `GET projects` | lists B only | `[]` | A absent | A only |
| `GET projects/{A}` · `/members` · `/workload` · `/tasks/board` · `/tasks` | NF | NF | NF | 200 |
| `POST projects/{A}/tasks` | NF | NF | NF | 200 |
| `GET/PUT/DELETE tasks/{taskInA}` and every `tasks/{id}/…` action | NF | NF | NF | 200 / rule-based |
| `GET tasks/{taskInA}/history` (also for a soft-deleted task in A) | NF | NF | NF | 200 |
| `GET/POST tasks/{taskInA}/time-entries`, `PUT/DELETE …/{entryInA}`; `…/{entryInA}` under `tasks/{taskInB}` | NF | NF | NF | 200 / NF for the mismatch |
| `GET tasks` (cross-project) | no A rows | `[]` | no A rows | A rows only |
| `GET notifications` + unread count | no A rows | `[]` | A rows hidden | A rows |
| `PUT notifications/{rowInA}/read` | NF | NF | NF | 200 |
| `projects/{A}/reports/*` with `userId` of an A member | NF | NF | NF | self only (403 for others) |
| `projects/{B}/reports/scorecard?userId=mA` (as Manager of B) | `*.UserNotFound` | — | — | — |
| `PUT tasks/{taskInA}/assignee` `{ assigneeId: mB }` (as `MA`) | — | — | — | assignee-not-found |
| `GET users/{mA}/avatar` (as `mB`, who shares no project) | NF | 200 | NF | 200 |
| Presence `Join("board:A")`, `Join("task:{taskInA}")` | `Presence.Join.NotFound` | same | same + connection aborted at removal | ok |
| **Compat (Default):** `GET tasks/board`, `POST tasks`, `GET users`, `GET users/workload`, `GET reports/scorecard` · `/team` · `/tasks` · `/export` | as `n0`: NF on each (`Project.Get.NotFound` for board/report routes, `GET users` and `workload`, never a list; `Task.Create.ProjectNotFound` for `POST tasks`, the same code as `POST projects/{id}/tasks` — amended after PR2 Gate A) | NF / 403 by policy | NF if removed from Default | 200 for a Default member |
| Compat `POST tasks` with `assigneeId` of a user outside Default (as a Default Manager) | — | — | — | assignee-not-found |
| Overdue job | flags overdue tasks in A **and** B | | | |

## 10. Acceptance criteria

PR1
- **AC1** Admin's token carries only `ManageUsers`. As Admin, `GET tasks/board`, `GET reports/team` and `GET notifications` return 403. *(Amended after PR2 Gate A, 2026-12-11: from PR2 on, those routes drop their permission policies and Admin gets the not-found response, never a 403, so Admin cannot probe: `GET tasks/board` and `GET reports/team` → 400 + `Project.Get.NotFound`, `GET notifications` → an empty list, as in §2 and the §9 leak matrix. The 403 above holds for PR1 only.)*
- **AC2** As Admin, `GET me`, `PUT me`, `PUT me/password` and `PUT me/avatar` work.
- **AC3** `GET users/accounts` returns every non-deleted account with `isLockedOut`, `lockoutEnd` and `accessFailedCount`. A non-Admin gets 403.
- **AC4** After 5 wrong passwords the account is locked for 60 min, `GET users/accounts` shows it locked with its end time, and a correct password is refused as locked.
- **AC5** `PUT users/{id}/unlock` → the account logs in with its **current** password. `MustChangePassword` and the refresh tokens are unchanged. A second unlock call is a no-op that returns success.
- **AC6** Manager and Member behaviour is unchanged (the existing suite passes untouched).

PR2
- **AC7** After M1–M3 on a copy of `mydb`:
  - one "Default" project
  - every non-deleted Manager/Member user is a member with the same role, and no Admin is a member
  - every task, including soft-deleted ones, has `ProjectId = Default`
  - the counts equal the pre-migration report
  - `Tasks.ProjectId` is NOT NULL
- **AC8** A system Manager creates a project and becomes its Manager. A system Member gets 403 on `POST projects`.
- **AC9** The leak-test matrix (§9) passes in full.
- **AC10** Adding an Admin, a deactivated, deleted or nonexistent user gives `Project.Members.UserNotEligible`. Adding an existing member gives `.AlreadyMember`.
- **AC11** Demoting, removing, or the leaving of, the last Manager gives `.LastManager`. Two concurrent demotions of the two remaining Managers leave at least one Manager (one gets `.Conflict`).
- **AC12** Removing a member from A, with tasks in A covering each R11 row, does this:
  - Backlog/Todo held → unassigned
  - InProgress held → Todo + unassigned
  - Review held → reviewer stepped off, Todo + unassigned
  - Review reviewed → reviewer cleared, still Review
  - Done held or reviewed → byte-identical before and after, with no history

  Each change has the history rows of the R11 table, with the remover as actor and reason "Removed from project". Their tasks in B are untouched, and their capacity token is bumped. The response lists the ids.
- **AC13** Assigning or setting a reviewer to a non-member is refused with the existing not-found code.
- **AC14** The F02 limit counts `InProgress` across projects: a user with 2 in A and 1 in B cannot start a 4th anywhere. The message does not name tasks or projects.
- **AC15** Being a Manager in A and a Member in B gives Manager powers only in A (`PUT tasks/{taskInB}/priority` → 403).
- **AC16** After removal, the removed user's open presence connection is aborted, and `Join` on A's scopes fails.
- **AC17** `GET tasks` returns tasks from all the caller's projects with `projectId`/`projectName`. A `projectId` filter for a project the caller is not in returns an empty page.
- **AC18** Changing a project member's system role to Admin gives `User.ChangeRole.HasProjectMemberships`.
- **AC19** The overdue job flags tasks in every project. A Quartz-scoped query without `IsSystem` returns no tasks (unit test).
- **AC20** The old client works unchanged against Default through the compat routes, and a user who is not a member of Default gets the not-found response on every compat route (leak matrix rows "Compat").

PR3: the ACs are written with the approved mock (§11).

## 11. UI brief (for product-manager and frontend-lead; no code; the mock is approved before PR3)

Reference: Azure DevOps. Organisation home lists the projects, and a project switcher sits at the top-left. Each project has its own Boards, and Project settings → Permissions/Teams shows members. The user's role is visible in settings.

**Information architecture**
```
/projects                         Projects page (landing for any non-Admin user)
/projects/:projectId/board        Board (today's /board)
/projects/:projectId/overdue      Overdue list
/projects/:projectId/team-capacity
/projects/:projectId/reports/{me,team,members/:userId}
/projects/:projectId/settings            General tab (Manager): edit name and description
/projects/:projectId/settings/members
/my-tasks                         cross-project, project tag on each row
/tasks/:id                        unchanged (task decides its project; header shows a project breadcrumb)
/profile                          unchanged
/accounts                         Admin only
```
- **Project switcher (as built, approved shell mock `docs/design/mocks/f12-projects-shell-mock.html`):** the project crumb of the top bar's breadcrumb `TaskFlow / [Project ⌄] / Page`, not a sidebar box. It lists only my projects (tile, name, role chip; scrolls when long): "All projects" is a sidebar item and creating a project is the **Create project** button on the Projects page. The last used project is remembered per user (local storage); it is the sticky project that the sidebar keeps on every page, and it drives the landing redirect and the fallbacks.
- **Projects page (as built):** title "Projects" (sidebar item "All projects"), cards with name, description, **my role** chip, "N members · M open", and a **Create project** button only with `CreateProjects`. Empty state: "You're not in any project yet. Ask a project manager to add you", with Create for creators. No tabs. My tasks (`/my-tasks`) has project filter chips ("All projects" default).
- **Create project dialog:** name (required, 100 max) and description (1000 max). On success, go to the new board.
- **Project navigation (as built):** the sidebar is on every page for a non-Admin: the sticky project's block (tile, name, my role), Board, Overdue, Team capacity, Reports, Members (Manager only; each from the project's `myPermissions`), a hairline, My tasks and All projects; "Project settings" (Manager) at the bottom; the only collapse control is the top bar toggle. The top bar has the sidebar toggle at the far left, the logo, no My tasks link and no theme button; there is no profile block in the sidebar (the avatar menu has Profile, a Theme flyout with Light / Dark / System, and Log out).
- **Project settings → Members** (Manager only, in the nav and by route: a Member who types the URL lands on the board; the read-only list for Members was dropped on 2026-12-12):
  - a table of avatar, name, role (dropdown for Managers), status (inactive tag) and remove
  - an "Add member" picker searching candidates (2+ characters) with a role choice
  - the last-Manager guard is shown before the request (disabled control with an explanation), and the server code is still handled
  - a remove confirmation lists what will happen (open tasks unassigned, reviews released)
  - "Leave project" for oneself: here for a Manager, and in the ⋯ menu of the project card on the Projects page for every role; disabled for the only Manager with "You are the only Manager. Make someone else a Manager before you leave." under the button
- **Admin detection (client):** the token permission `ManageUsers`. Fragile if another role ever receives it; see SPEC §14 backlog.
- **Admin:** no project switcher, no project nav, no bell, no search, no New task. The top bar is the toggle, logo and name, and the avatar menu (the theme is in that menu); the sidebar shows Accounts only. Accounts gains a "Locked until …" status and an **Unlock** action (PR1).
- **Admin wording for orphaned projects (PR3, Accounts):**
  - The **Deactivate confirm** for a user with `soleManagerOfProjectCount > 0`: "{name} is the only manager of {N} project(s). If you deactivate this account, those projects keep working but nobody can manage their members or plan their work. To fix that later, reactivate {name}."
  - The **Account row and detail** for a *deactivated* user with `soleManagerOfProjectCount > 0`: a warning tag "Only manager of {N} project(s)" and the hint "Reactivate to restore management of those projects." The button next to the hint is labelled **Reactivate** (as built; the approved mock says "Activate").
  - Admin never sees project names. The copy says "project(s)" with the count only.
- **User with no project:** the Projects empty state. My tasks shows empty, the bell is empty.
- **Project context on existing screens:** the board, overdue, team capacity and reports read `:projectId` from the URL. Pickers list only that project's members. My tasks and bell rows show a project tag that links into the project. An unknown or forbidden `:projectId` renders the standard Not found page (same as a missing route).

**Questions for the designer**
1. Switcher: in the sidebar header or in a top bar? How does it behave at 390 px?
2. Projects page: cards or a table? What on a card (role chip, counts, last activity)?
3. Is "my role" shown on every project page header, or only in the switcher and settings?
4. Members page: role change inline (dropdown) or via a dialog? Remove-member confirmation copy listing the affected tasks?
5. The last-Manager guard: disabled control with a tooltip, or an inline message?
6. Project tag style on My tasks rows and bell items (colour per project or neutral)?
7. Empty states: no projects; project with no tasks; Members page with only me.
8. Where the "+ New project" entry lives besides the Projects page.
9. Admin shell: does Accounts become the only top-level item, with Profile in the user menu?
10. Breadcrumb on Task detail (`Project › #123`)?

## 12. Open questions — each with a recommendation

| # | Question | Recommendation |
|---|---|---|
| Q1 | How to model "who may create a project" | Keep system role **Manager** (3) = may create projects (`CreateProjects` claim). Admin grants or withdraws it with the existing change-role action. Relabel it in the UI as "Manager (can create projects)" to avoid confusion with the project role. |
| Q2 | D3 says 404, but the codebase returns 400 for not-found | **Decided 2026-12-10: keep 400.** A non-member's response must be byte-for-byte the missing-id response (R14). A 404 switch is a separate follow-up, sized in §14. |
| Q3 | F02 limit across projects? | **Global** per person, the message names only the limit, and the team capacity page shows only project counts. Accept that a Manager may see "2 in progress" and still get "limit reached". |
| Q4 | F11 daily time cap across projects? | **Global** per person, same reasoning. |
| Q5 | Removing a member who holds work | **Decided, amended 2026-12-10:** the R11 cascade. Backlog/Todo → unassign. InProgress and Review held → back to Todo, unassigned (Review also steps the reviewer off). Reviewed Review → reviewer stepped off. Done → untouched. Every change writes history. Removal is never blocked. |
| Q6 | Existing tasks assigned to, or reviewed by, an **Admin** (Admins become non-members) | Count them before M2. Recommended: leave them as they are (no data change). They appear as "not a member" and a Manager reassigns them. R19 applies to new writes only. |
| Q7 | Deactivating a user who is the sole Manager of a project | **Decided, amended 2026-12-10:** allow it. The project is orphaned but intact, and recovery is reactivating that user (§4.5). The Admin UI states this in its own words (§11). No Admin back door into project data. "Sole Manager" means no other **active** Manager (amended after PR2 Gate A); R10's last-Manager guard stays row-based. |
| Q8 | Promoting a project member to system Admin | Refuse while they hold memberships (R12). They must leave or be removed first. |
| Q9 | The add-member picker searches users outside the project (org directory) | Allowed for project Managers only: 2+ characters, active non-Admin users, at most 20 results, name and avatar only. |
| Q10 | Audit trail for membership changes | Yes: `ProjectHistories`, write-only in PR2, read view later. |
| Q11 | Project rename / delete / archive; moving a task between projects | Rename only, in F12. Delete, archive and move-task are a later feature. |
| Q12 | Notify a user added to a project | **Decided:** no bell row in F12 (the project appears in the switcher). Roadmap follow-up added: "Project membership notifications" (needs `TaskNotifications.TaskId` nullable or a separate store). |
| Q13 | Keep the old routes during PR2→PR3 | Yes, bound to Default **with Default membership enforced** (non-member → not-found response; in the leak matrix). PR3 removes them together with `RemoveLegacyTaskClaims`. |
| Q14 | PR1 includes a minimal client change | Yes, otherwise Admin's Accounts page (which lists from `GET users`) breaks on `main`. |
| Q15 | Should lockout end existing sessions, or block refresh? | No. Lockout throttles password guessing only. Deactivation is the tool for ending access. |
| Q16 | Username oracle in the login lockout replies (pre-existing) | Out of F12. Log it in ROADMAP "Found in review" as a separate security fix. |
| Q17 | A personal report across projects | Deferred. F12 reports are per project. |
| Q18 | Fresh database (no tasks, no users): create "Default"? | Only when there is data to move (conditional `INSERT … SELECT … WHERE EXISTS`). This keeps `mydb_test` and new installs clean. |
| Q19 | May a Manager demote or remove themselves? | Yes, unless they are the last Manager. |
| Q20 | Deactivated users in the Default backfill | Include them (with their equivalent role), so reactivation restores access and history names stay members. |

## 13. Risks, highest first
1. **Data leak through a missed path.** Watch especially:
   - `IgnoreQueryFilters()` call sites (deleted-task history, capacity count)
   - the presence `task:{id}` join, which today has no check
   - the avatar route
   - notification counts
   - report `userId` parameters
   - the compat routes

   Mitigations: the fail-closed filter, the central check, the allow-list test and the full leak matrix as automated tests.
2. **Backfill.** `AutoMigration=true` would apply M1–M3 in one start-up, with no pause to verify. Other dangers:
   - forgetting soft-deleted tasks (they would then fail M3, or be orphaned from history)
   - tasks held by Admins (Q6)
   - the `Tasks` rebuild in M3 locking writes

   Mitigations: `AutoMigration=false` for the rollout, backup, the pre-count report, applying each migration by name, the M3 guard plus a single atomic `ALTER` (§8.3).
3. **Permission-token lag.** For ≤15 min after PR1 is applied, an Admin's old token still has task claims, and there is no revocation. After PR2, project rights never come from the token. A system-role change lags ≤15 min for `CreateProjects` only.
4. **Test fixture churn.** Every DB test that creates tasks now needs a project and memberships. Budget for it in PR2. Keep `[Collection(DatabaseCollection.Name)]` on every new class.
5. **Query cost.** A correlated `EXISTS` per task row on every query. It is covered by the unique `(ProjectId, UserId)` index and the new `(ProjectId, IsDeleted, Status)` index. Check `EXPLAIN` on the board query in PR2.

## 14. Follow-up (not F12): HTTP 404 for not-found

Proposed separately, as asked on 2026-12-10. F12 keeps 400.
- **Smallest change:** one global result filter, or a single override in `BaseController`. It rewrites a `BadRequestObjectResult` whose `ExecutionRes.ErrorCode` ends in `.NotFound` (or is in an explicit list) into a 404 with the same body. Every controller today returns `BadRequest(response)` directly, at **46** call sites in `Controllers/V1`, so a per-call-site helper would touch all of them. The filter is the one-place change. A list of codes is safer than a suffix match, because the suffix also catches `*.UserNotFound` and `*.AssigneeNotFound`, which are validation-style failures on a found resource.
- **Client impact:** none functional. `FE/src/api/client.ts` throws `ApiError` for any non-2xx, and only 401 and 403 are compared by status (`client.ts`, `errorMessages.ts`, the two planning mutations). Everything else branches on `errorCode`. A grep of the client for 400/404 comparisons is part of that follow-up's verification.
- **Test impact:** about 10 backend assertions expect `BadRequest` next to a `*NotFound` code, across ~12 test files that mention `NotFound`. They change from 400 to 404. No client test checks a 400/404 status.
- **Contract:** a status change on every not-found response, announced as a breaking change for any other client. It needs its own small spec and approval.
