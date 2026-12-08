# F12 — Roles clean-up and multi-project

Status: **Planned — Gate A (design), awaiting sign-off.** Decision record: [ADR 0011](../adr/0011-projects-and-per-project-roles.md). User decisions D1–D7 (2026-12-08) are fixed. Concerns are raised as Q-items at the end, never re-decided here.
Checked against `main` at `5cf130b` (2026-12-08).

## 0. What exists today (verified)

| Area | Fact in code | Consequence for F12 |
|---|---|---|
| Permissions | JWT `RolePolicy` claims from `RoleClaims`, seeded by `RoleClaimConfiguration` in positional id blocks: Admin 1–18, Manager 1001–1017, Member 2001–2006. `SeedRole` numbers rows by array position. | Removing a permission from the middle of an array renumbers every later row. `SeedRole` must switch to explicit `(id, permission)` pairs before any row is removed (PR1). |
| Token | Access token is 15 min (`Jwt:ExpirationMinutes`). Refresh **re-reads** `RoleClaims` (`AuthService.Refresh`). | A system-level claim change takes effect within ≤15 min with no forced logout. |
| Gate on everything | `/me`, `/me/*`, `GET /users/{id}/avatar`, `PresenceHub`, `/workflow`, `/notifications` and `/time-entries` are all `ViewTasks`. | Stripping `ViewTasks` from Admin (D1) would take away Admin's own profile. Those routes move to "any authenticated user" (R4). |
| Account list | The client's Accounts page lists from `GET /users` (`ViewTasks`, the assignee-picker source). Lockout state is only on `GET /users/{id}` (`ManageUsers`). | Admin needs an account list of its own (`GET /users/accounts`). |
| Visibility | `TaskItem` has one query filter, `!IsDeleted`. No row-level filter anywhere. The presence hub lets any caller join `task:{anyId}` without checking that the task exists. | Everything in §4. |
| Not-found status | A business failure is HTTP 400 plus `errorCode`, including `Task.Get.NotFound`. The client branches on `errorCode`. | D3 wants 404, which is a status change (Q2). |
| Search | No search endpoint exists (`SearchReq` is scaffold, unused by task code). | Nothing to scope now. R15 binds any future search. |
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
- **R4** Self-service routes (`/me`, `/me/password`, `/me/avatar`, `/me/summary`) and `/workflow` require only an authenticated caller, with no permission. `GET /users/{id}/avatar` returns the picture only if the caller **is** the user, **or** shares a project with them, **or** holds `ManageUsers`. Otherwise it returns 404 (`User.Avatar.NotFound`).

**Projects and membership**
- **R5** A project has a name of 1–100 characters (trimmed), an optional description of up to 1000 characters, and a concurrency `Version`. Names are **not unique** across the system (a uniqueness reply would reveal another project). Any duplicate-name check is done only among the caller's own projects, and only as a UI warning (Q11).
- **R6** Only a caller with `CreateProjects` may create a project. The creator becomes its first `Manager` in the same commit (D2).
- **R7** Each `ProjectMembers` row carries one project role: `Manager` (1) or `Member` (2). A person can hold different roles in different projects. A user may appear at most once per project (unique `(ProjectId, UserId)`) (D4).
- **R8** Only a project Manager may add members, change a member's role, remove members and rename the project. Any member may remove **themselves** (leave) (D2).
- **R9** Eligibility to be added: the user exists, is not soft-deleted, is active, and is **not** an Admin. Anyone else gets `Project.Members.UserNotEligible` (one code for every reason, so the picker shows nothing extra).
- **R10** A project always has at least one Manager. Removing, demoting or self-leaving the **last** Manager is refused with `Project.Members.LastManager`. Concurrent membership changes are serialised by bumping `Projects.Version` in the same commit (kit Recipe 14).
- **R11** Removing a member (by a Manager, or by leaving) does this, in **one** commit with history (actor = whoever removed):
  - (a) Unassigns their `Todo` and `InProgress` tasks in that project → `AssigneeChanged` (3), reason `"Removed from project"`.
  - (b) Steps them off as reviewer on `Review` tasks in that project → `ReviewSteppedOff` (10), same reason. This also clears `ReviewCompletedAt`, as ADR 0010 does.
  - (c) Leaves `Review` and `Done` tasks they **hold** as assignee unchanged. Assignment is locked there (F01 D12). The way out is the same as for a deactivated holder (ADR 0010): the reviewer sends the task back, then a Manager reassigns it.
  - (d) Leaves their time entries and history untouched.
  - (Q5.)
- **R12** A user's system role cannot change to `Admin` while they hold any project membership (`User.ChangeRole.HasProjectMemberships`) (Q8).

**Visibility (D3, D5)**
- **R13** A user sees a project, its tasks, history, time entries, members, reports, workload, presence and task notifications **only** while they are a member. There is no "see all projects" for anyone, including Admin and a system Manager.
- **R14** On every project-scoped endpoint, a non-member's request on an existing id returns exactly the response for a **nonexistent** id: same HTTP status (404, Q2), same `errorCode`, same body. This applies to projects, tasks, time entries, notifications and members.
- **R15** Every list, picker, count, report, search (future) and presence roster includes only rows from projects the caller is a member of. A user picker lists only members of **the current** project.
- **R16** Removal takes effect on the next request (membership is read from the database, never from the token). Open presence connections for that project are dropped (§5.7).

**Tasks inside projects**
- **R17** Every task belongs to exactly one project (`Tasks.ProjectId NOT NULL`). F12 does not move tasks between projects (Q11).
- **R18** Task ids stay global. `#id` and `/tasks/{id}/…` are unchanged. The server derives the project from the task row.
- **R19** The assignee and reviewer must be **active members of the task's project**. A non-member gets the operation's existing assignee- or reviewer-not-found code (not a new code, so it is not an oracle).
- **R20** The F01, F02, F03, F05, F10 and F11 rules are unchanged **inside** a project. Today's `Manager` powers belong to project `Manager`, and today's `Member` powers to project `Member` (permissions matrix §2).
- **R21** Person-level limits stay global (ADR 0011 §7). The F02 `InProgress` limit counts all of the assignee's tasks across every project. The F11 daily time cap counts all of the person's entries. The error text keeps naming the limit only, never other projects' tasks or totals (Q3, Q4).

## 2. Permissions matrix

System role × project role × action. ✔ = allowed, ✖ = refused (403 + `Project.Access.Forbidden` for a member, R14 404 for a non-member). "Own" = the caller is the subject (assignee / reviewer / entry owner) under the existing F01 and F11 rules.

| Action | Admin (system) | Non-member (any non-Admin) | Project Member | Project Manager |
|---|---|---|---|---|
| Account tooling (list, create, role, deactivate/activate, reset password, unlock, remove avatar) | ✔ | ✖ 403 (policy) | ✖ 403 | ✖ 403 |
| Own profile, password, avatar, `/me/summary` | ✔ | ✔ | ✔ | ✔ |
| Create project | ✖ | ✔ only if system `Manager` (`CreateProjects`) | same | same |
| List *my* projects | ✔ (always empty) | ✔ (own only) | ✔ | ✔ |
| View project, members, board, tasks, history, time entries, workload, presence | ✖ 404 | ✖ 404 | ✔ | ✔ |
| Rename project | ✖ 404 | ✖ 404 | ✖ 403 | ✔ |
| Add / remove member, change member role | ✖ 404 | ✖ 404 | ✖ 403 (leave self ✔) | ✔ (R10 guard) |
| Search candidates to add (§3) | ✖ | ✖ 404 | ✖ 403 | ✔ |
| Create task, edit title/description, move (F01 rules) | ✖ 404 | ✖ 404 | ✔ | ✔ |
| Assign self / unassign self | ✖ 404 | ✖ 404 | ✔ | ✔ |
| Assign anyone (`AssignAnyone`), set priority and due date (`PlanTasks`) | ✖ 404 | ✖ 404 | ✖ 403 | ✔ |
| Take / finish / step off review (F11, own rules) | ✖ 404 | ✖ 404 | ✔ | ✔ (+ step someone off with a reason) |
| Delete task, reopen `Done → Review` | ✖ 404 | ✖ 404 | ✖ 403 | ✔ |
| Log / edit / delete own time | ✖ 404 | ✖ 404 | ✔ | ✔ |
| Own scorecard and drill-down in the project | ✖ 404 | ✖ 404 | ✔ (self only) | ✔ |
| Team report, other member's scorecard, export | ✖ 404 | ✖ 404 | ✖ 403 | ✔ |
| Bell (notifications) | ✖ (always empty) | only their own projects' rows | ✔ | ✔ |

`ProjectRolePolicies` (Common, beside `RolePolicies`) maps each role to the permissions it has, using the **existing** permission names so the service rules read the same:

| Project role | Permissions |
|---|---|
| Member | `ViewTasks`, `CreateTasks`, `UpdateTasks`, `MoveTasks`, `AssignTasks`, `ReviewTasks` |
| Manager | Member's + `PlanTasks`, `AssignAnyone`, `DeleteTasks`, `ReopenTasks`, `ViewReports`, `ExportReports`, `ManageProjectMembers` (new) |

Service methods that today take `string[] callerPermissions` from the token get them from the `ProjectAccess` instead. Their rules stay the same.

## 3. Endpoints (contract)

Envelope, `TrimData`, the try/catch convention and `[Authorize]` (class level) are as in every controller today. **404** = `NotFound(response)`, a new `BaseController` helper (Q2). **403** = `Project.Access.Forbidden`. New message classes: `ProjectControllerMS` and additions to `UserControllerMS`.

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
| GET | `projects/{projectId}/member-candidates?keyword=` | project Manager | `keyword` 2..50 | `ResultRes<UserRes[]>`, at most 20: active, non-Admin, not yet a member, matching `userName`/`displayName` prefix (Q9) |
| POST | `projects/{projectId}/members` | project Manager | `{ userId: long, role: "Manager"\|"Member", version: Guid }` | `ResultRes<ProjectMemberRes>` |
| PUT | `projects/{projectId}/members/{userId}/role` | project Manager | `{ role, version }` | `ResultRes<ProjectMemberRes>` |
| DELETE | `projects/{projectId}/members/{userId}?version=` | project Manager, or the member themselves | — | `ResultRes<ProjectMemberRemovedRes>` |

Shapes:
```
ProjectListItemRes { id, name, description, myRole: "Manager"|"Member", memberCount, openTaskCount, createdAt }
ProjectRes        { id, name, description, version, myRole, myPermissions: string[], memberCount, createdAt }
ProjectMemberRes  { userId, userName, displayName, avatarUrl, role, isActive, addedAt }
ProjectMemberRemovedRes { unassignedTaskIds: long[], steppedOffReviewTaskIds: long[], projectVersion }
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
| POST | `projects/{projectId}/tasks` | `tasks` | same body. New code `Task.Create.ProjectNotFound` (404) |
| GET | `projects/{projectId}/workload` | `users/workload` | per-project counts, members only |
| GET | `projects/{projectId}/reports/scorecard` · `/team` · `/tasks` · `/export` | `reports/*` | `userId` must be a member of the project, otherwise the existing `*.UserNotFound` |

Cross-project (aggregate over the caller's projects, Q-free by R15):
- `GET tasks` stays and becomes "tasks in any project I belong to". It gains an optional `projectId` filter. It feeds **My tasks** and the review queue.
- `GET notifications` / `PUT notifications/{id}/read` / `PUT notifications/read-all` keep their routes. Rows are filtered by membership, and `read-all` marks only visible rows.

Id-based routes are unchanged (`tasks/{id}`, `/status`, `/reopen`, `/priority`, `/due-date`, `/assignee`, `/take-review`, `/finish-review`, `/step-off-review`, DELETE, `/history`, `/time-entries`, `/time-summary`). The task's project is checked, and a non-member gets the operation's existing `*.NotFound` code as 404.

Additive response fields:
- `projectId` on `TaskDetailRes`, `TaskSummaryRes`, `BoardCardRes` and `NotificationRes`.
- `projectName` on `TaskSummaryRes` (from `GET tasks` only) and on `NotificationRes`.

**Compatibility, PR2 → PR3 only (Q13).** The old collection routes `tasks/board`, `POST tasks`, `users`, `users/workload` and `reports/*` stay, bound to the Default project with the same membership check (a non-member of Default gets 404 or an empty result). PR3 deletes them.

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
| `tasks/{id}` (any action) | `ForTask(id)` | 404 `Task.<Op>.NotFound` |
| `tasks/{taskId}/time-entries/{id}` | `ForTask(taskId)`, **and** the entry's `TaskId == taskId` | 404 `TimeEntry.<Op>.NotFound` |
| `notifications/{id}/read` | `RecipientUserId == caller` (today) **and** the notification's task is visible | 404 (changed from today's 400) `Notification.MarkRead.NotFound` |
| `projects/{projectId}/…` | `ForProject` | 404 `Project.*.NotFound` |
| `assigneeId` / `userId` in a body or query | target is an active member of the same project | the operation's existing `*NotFound` user code |
| presence `task:{id}` / `board:{projectId}` | `ForTask` / `ForProject` at `Join` | `HubException("Presence.Join.NotFound")`, same as a bad id |
| `users/{id}/avatar` | R4 | 404 `User.Avatar.NotFound` |

### 4.4 Cross-project behaviour (a user in A and B)

| Surface | Aggregate or per project | Why |
|---|---|---|
| My tasks (`GET tasks`, `/me/summary`) | **Aggregate** over my projects, each row tagged with its project | It is the person's own work. Splitting it hides overload, and nothing leaks because every row is theirs. |
| Review queue | Aggregate, with a project filter | Same reason. |
| Bell | **Aggregate**, project name on each row. Rows from a project I have left are hidden. | One inbox per person. Rows from a left project would leak titles. |
| Capacity limit (F02) | **Global** per person (R21) | Protects the person. A per-project limit multiplies with the number of projects. |
| Team capacity page | **Per project** (members and that project's counts) | It is a Manager's planning view of one team. Counts from other projects are not theirs to see. Side effect: a member can show 2 in progress here and still be refused a 3rd move. The refusal text says the limit was reached "across their work" (Q3). |
| Reports (F09) | **Per project** | They are a Manager's tool, scoped like the team. A cross-project personal report is deferred (Q17). |
| Search | None today. Any future search must use the filtered `TaskItem` set. | R15 |
| Presence | Per project (`board:{projectId}`), per task (`task:{id}`) | §5.7 |

### 4.5 Other decisions
- **Numbering:** global `#id` (ADR 0011 §6). Gaps in the id sequence reveal only that other activity exists, never what it is.
- **Assignee eligibility:** R19. Task create and assign check membership inside the same retried block as the capacity token (F02 Recipe 14), so a concurrent removal cannot slip between the check and the write. Membership removal bumps `Projects.Version`, which forces a retry.
- **Member removal:** R11. Last Manager: R10.
- **Deactivated sole Manager:** the project keeps its Manager row. Members keep working, but nobody can manage membership until the account is reactivated. Admin cannot see the project (D1). The deactivate response gains `soleManagerOfProjectCount: number` so Admin can see the consequence without seeing names (Q7).

## 5. Impact analysis

| Feature / surface | What changes | What leaks if forgotten | How scoping is enforced |
|---|---|---|---|
| **F01 workflow** (`TaskService.Move/Reopen/Update/Delete/…`) | `ForTask` first. Permissions come from `ProjectAccess`. Transition table unchanged. | Moving or editing another project's task by id. | 4.1 + 4.2 (the task load returns null → NotFound) |
| **F02 capacity** | Count stays global (R21). Assignee must be a member (R19). Message unchanged (limit only). | Assigning a non-member, which hands them a task in a project they cannot see. Message naming other-project tasks. | R19 check inside the retried block. The count query runs **as system** (`IgnoreQueryFilters` allow-listed) and returns only a number. |
| **F03 / F10 sorting, read models** | Board and list queries add `ProjectId == x`. New index `(ProjectId, IsDeleted, Status)`. Sort code unchanged. | A board without the project filter shows every project the caller belongs to. | Route requires `projectId`. The filter covers the rest. |
| **F04 history** | Read via `ForTask(includeDeleted)`. New reason text for R11 events. Optional `ProjectHistories` table (Q10). | History of a task in another project, including deleted tasks (which bypass the filter). | Allow-listed `IgnoreQueryFilters` + explicit `ForTask` |
| **F05 overdue scan job** | Declares `IsSystem` in its scope. Logic unchanged; it scans every project. | Without the flag it silently flags nothing (fails closed). No leak, but a broken feature. | Job test: the scan flags tasks in two projects. |
| **F06 notifications** | List, count and read-all join `Tasks` (filtered), so rows from left projects disappear. Read by id → 404 when invisible. Rows gain `projectId`/`projectName`. Creation unchanged (recipients are always members, because R11 unassigns on removal). | Titles of tasks in a project the user left. The unread count including them. | Join to the filtered `Tasks` |
| **F07 presence** | Room `board` → `board:{projectId}`. `Join` checks `ForProject`/`ForTask` (today `task:{id}` has no check). On removal, `IUserPresenceNotifier.NotifyProjectAccessRevoked(userId, projectId)` aborts that user's connections. The client reconnects and rejoins only scopes it can still access. Hub gate: authenticated (no `ViewTasks`). | Viewer names on another project's board or task. Holding a room after removal. | Check at `Join` + abort on removal |
| **F08 accounts** | Admin list + unlock (G1, G2). Admin strip. R12 on change role. Deactivate reports sole-Manager count. Dev seed adds its users to Default. | Admin reading tasks with a pre-PR1 token for ≤15 min (§8.4). | Claims + R2 |
| **F09 reports** | Routes under `projects/{projectId}`. Every query adds `ProjectId`. `userId` must be a member. Export file name includes the project name. | Team metrics over all projects. Scorecard of a non-member. | 4.1 + route |
| **F11 review / time log** | Reviewer must be a member (R19). Time entries via `ForTask`, and the entry must belong to `taskId`. Daily cap global (R21). Removed member's entries stay. | Logging time on, or reading, entries of another project's task. Entry-id IDOR across tasks. | 4.1, 4.3, filter on `TimeEntry` |
| **User directory / pickers** (`GET users`) | Pickers use `projects/{id}/members`. `GET users` becomes a compat route (Default only) and is removed in PR3. Add-member uses `member-candidates`. | The full user list, roles and active flags to every user. | Route change |
| **Search** | None exists. | — | R15 for the future |
| **Team capacity page** (`users/workload`) | `projects/{id}/workload`, members only, project counts only. | Workload of people outside my projects. | Route + filter |
| **My tasks** | `GET tasks` aggregate across my projects + `projectName`. `/me/summary` counts only tasks in my projects. | Counts from left projects (assignee rows left in Review/Done after removal, R11c). | Filter |
| **Profile, avatar** | Authenticated. Avatar visible per R4. | Avatars and existence of arbitrary user ids. | R4 |
| **Client permission gating** | Today it uses token permission strings (`useHasPermission`). Inside a project, PR3 uses `ProjectRes.myPermissions`. System gates (`ManageUsers`, `CreateProjects`) stay on the token. | UI showing actions the server refuses (presentation only, not a leak). | PR3 |

## 6. History and notification shapes

- **No new `TaskHistoryEvent` values.** R11 writes the existing `AssigneeChanged` (3: from = user id, to = null) and `ReviewSteppedOff` (10). `Reason = "Removed from project"`, actor = the remover (null never: it is always a person).
- **`ProjectHistories` (Q10, recommended in PR2, write-only).** Append-only. Columns: `ProjectId`, `Event` (`Created` 1, `Renamed` 2, `MemberAdded` 3, `MemberRemoved` 4, `MemberRoleChanged` 5, `MemberLeft` 6), `ActorUserId`, `SubjectUserId?`, `FromValue?`, `ToValue?`, audit columns. Rows are written in the same commit as the change. No read endpoint in F12.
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
| M3 | `RequireTaskProjectId` | First a guard: `SIGNAL` if any `Tasks.ProjectId IS NULL`. Then `MODIFY ProjectId bigint NOT NULL`, add FK `FK_Tasks_Projects_ProjectId` (RESTRICT) and `IX_Tasks_ProjectId_IsDeleted_Status`. | **Table rebuild** of `Tasks` (NOT NULL + FK). On today's dev data that is seconds, and it locks writes on `Tasks` for that time. | Drop FK and index, make the column nullable |

Claims for Manager and Member (1001–1017, 2001–2006) are **not** deleted in PR2: the old client still gates its navigation on them (Q13). PR3 adds `RemoveLegacyTaskClaims` (`DeleteData` 1001–1017, 2001–2006; `Down` re-inserts them), together with the client switch.

### 8.3 Applying safely
1. **Before M2 (read-only), report** how many tasks will be backfilled, how many members each role will get, how many soft-deleted tasks there are, and how many tasks have an **Admin** as assignee or reviewer (Q6). The user decides on that number before M2 is applied.
2. **Backup first**, every database, every time: `docker exec <mysql container> mysqldump --single-transaction --routines --databases mydb > <backup path>`. Credentials come from the environment, never written in a command or a file. Restore with `mysql < <backup path>`.
3. **`mydb`**: the API runs with `AutoMigration=true`, which would apply M1–M3 in one go at start-up. Apply step by step with `dotnet ef database update AddProjects` → verify → `… BackfillDefaultProject` → verify counts against step 1 → `… RequireTaskProjectId`. Do not start the API until all three are applied, or start it with the environment override `AutoMigration=false` (no file edit).
4. **`mydb_test`**: `DatabaseFixture` migrates it to the latest on every test run, and on a clean database M2 inserts nothing (Q18). Running the PR2 tests *is* applying M1–M3 to `mydb_test`, so it needs that approval. Fixtures create their own projects and members.
5. **Rollback**: `dotnet ef database update <previous migration>` runs M3 → M2 → M1 `Down`, in reverse. Data written in new projects is lost on rollback past M1, so restore the backup instead if real projects were created. PR1's migration rolls back independently.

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
  - compat routes (Q13), `ProjectHistories` (Q10)
  - the `IgnoreQueryFilters` allow-list test
- **Must not change:**
  - F01 transitions, F02 counting, F03/F10 sort keys, F05 scan logic or F11 rules inside a project
  - existing error-code strings (only the status of `*.NotFound` moves to 404, Q2)
  - the client
  - `QuartzContext`
  - Manager and Member claims
- **Verify:** build, the full backend test suite on `mydb_test` (approval), plus the leak matrix below as automated tests, plus the migration rehearsal on a copy of `mydb` (§8.3 counts before and after).

### PR3 — UI (`feature/f12-pr3-projects-ui`), after the visual mock is approved
- **In:**
  - project switcher, Projects page, Create project dialog, Project settings → Members
  - routes `/projects/:projectId/{board,overdue,team-capacity,reports/*}`
  - per-project gating via `myPermissions`, project tags on My tasks and the bell
  - empty states
  - presence on `board:{projectId}`
  - deletion of the compat routes and `RemoveLegacyTaskClaims` (Q13)
- **Must not change:** the server rules, endpoints other than the compat-route deletion, and the design tokens.
- **Verify:** typecheck, lint, Vitest, build. A browser walk-through as Admin, as a Manager in A + Member in B, and as a user with no project.

### Merge order
PR1 → PR2 → PR3, each merged only after the previous one is on `main`. PR2 and PR3 may be **developed** in parallel once the §3 contract is signed. PR3 merges only after PR2 has had its migrations applied to a backed-up `mydb`. `main` stays usable between merges: after PR1, Admin uses Accounts; after PR2, the old client works against Default through the compat routes.

### Leak-test matrix (PR2, automated; fixture: projects A and B, `mA` Member of A only, `MA` Manager of A, `mB` Member of B, `admin`, `xA` removed from A)

| Endpoint | `mB` (non-member) | `admin` | `xA` (removed) | `mA` |
|---|---|---|---|---|
| `GET projects` | lists B only | `[]` | A absent | A only |
| `GET projects/{A}` · `/members` · `/workload` · `/tasks/board` · `/tasks` | 404 | 404 | 404 | 200 |
| `POST projects/{A}/tasks` | 404 | 404 | 404 | 200 |
| `GET/PUT/DELETE tasks/{taskInA}` and every `tasks/{id}/…` action | 404, same body as id 999999 | 404 | 404 | 200 / rule-based |
| `GET tasks/{taskInA}/history` (also for a soft-deleted task in A) | 404 | 404 | 404 | 200 |
| `GET/POST tasks/{taskInA}/time-entries`, `PUT/DELETE …/{entryInA}`; `…/{entryInA}` under `tasks/{taskInB}` | 404 | 404 | 404 | 200 / 404 for the mismatch |
| `GET tasks` (cross-project) | no A rows | `[]` | no A rows | A rows only |
| `GET notifications` + unread count | no A rows | `[]` | A rows hidden | A rows |
| `PUT notifications/{rowInA}/read` | 404 | 404 | 404 | 200 |
| `projects/{A}/reports/*` with `userId` of an A member | 404 | 404 | 404 | self only (403 for others) |
| `projects/{B}/reports/scorecard?userId=mA` (as Manager of B) | `*.UserNotFound` | — | — | — |
| `PUT tasks/{taskInA}/assignee` `{ assigneeId: mB }` (as `MA`) | — | — | — | assignee-not-found |
| `GET users/{mA}/avatar` (as `mB`, who shares no project) | 404 | 200 | 404 | 200 |
| Presence `Join("board:A")`, `Join("task:{taskInA}")` | `Presence.Join.NotFound` | same | same + connection aborted at removal | ok |
| Overdue job | flags overdue tasks in A **and** B | | | |

## 10. Acceptance criteria

PR1
- **AC1** Admin's token carries only `ManageUsers`. As Admin, `GET tasks/board`, `GET reports/team` and `GET notifications` return 403.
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
- **AC12** Removing a member unassigns their Todo/InProgress tasks and steps them off Review tasks in that project only, writing history with the remover as actor. Their tasks in other projects are untouched.
- **AC13** Assigning or setting a reviewer to a non-member is refused with the existing not-found code.
- **AC14** The F02 limit counts `InProgress` across projects: a user with 2 in A and 1 in B cannot start a 4th anywhere. The message does not name tasks or projects.
- **AC15** Being a Manager in A and a Member in B gives Manager powers only in A (`PUT tasks/{taskInB}/priority` → 403).
- **AC16** After removal, the removed user's open presence connection is aborted, and `Join` on A's scopes fails.
- **AC17** `GET tasks` returns tasks from all the caller's projects with `projectId`/`projectName`. A `projectId` filter for a project the caller is not in returns an empty page.
- **AC18** Changing a project member's system role to Admin gives `User.ChangeRole.HasProjectMemberships`.
- **AC19** The overdue job flags tasks in every project. A Quartz-scoped query without `IsSystem` returns no tasks (unit test).
- **AC20** The old client works unchanged against Default through the compat routes.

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
/projects/:projectId/settings/members
/my-tasks                         cross-project, project tag on each row
/tasks/:id                        unchanged (task decides its project; header shows a project breadcrumb)
/profile                          unchanged
/accounts                         Admin only
```
- **Project switcher:** the top of the sidebar, above the project navigation. It shows the current project name and "my role" and lists my projects, plus "All projects" and "+ New project" for creators. The last used project is remembered per user (local storage) and drives the landing redirect.
- **Projects page:** cards or a list with name, description excerpt, **my role** chip, member count, open task count, and a **Create project** button only with `CreateProjects`. Empty state: "You're not in any project yet. Ask a project manager to add you", with Create for creators.
- **Create project dialog:** name (required, 100 max) and description (1000 max). On success, go to the new board.
- **Project settings → Members** (Manager only in the nav, read-only list for Members):
  - a table of avatar, name, role (dropdown for Managers), status (inactive tag) and remove
  - an "Add member" picker searching candidates (2+ characters) with a role choice
  - the last-Manager guard is shown before the request (disabled control with an explanation), and the server code is still handled
  - a remove confirmation lists what will happen (open tasks unassigned, reviews released)
  - "Leave project" for oneself
- **Admin:** no project switcher, no project nav, and no bell. The sidebar shows Accounts and Profile. Accounts gains a "Locked until …" status and an **Unlock** action (PR1).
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
| Q2 | D3 says 404, but the codebase returns 400 for not-found | Add `BaseController.NotFound(response)` and return **404** for every `*.NotFound` code on project-scoped endpoints, both for missing rows and non-members. The codes stay the same and the client branches on `errorCode`, so only the status changes. Announce it as a contract change. |
| Q3 | F02 limit across projects? | **Global** per person, the message names only the limit, and the team capacity page shows only project counts. Accept that a Manager may see "2 in progress" and still get "limit reached". |
| Q4 | F11 daily time cap across projects? | **Global** per person, same reasoning. |
| Q5 | Removing a member who holds work | Auto-unassign Todo/InProgress and step them off reviews, with history (R11). Do not block the removal. |
| Q6 | Existing tasks assigned to, or reviewed by, an **Admin** (Admins become non-members) | Count them before M2. Recommended: leave them as they are (no data change). They appear as "not a member" and a Manager reassigns them. R19 applies to new writes only. |
| Q7 | Deactivating a user who is the sole Manager of a project | Allow it, and show "sole Manager of N projects" (count only) in the confirm step. Recovery is reactivation. No Admin break-glass into projects (D1). |
| Q8 | Promoting a project member to system Admin | Refuse while they hold memberships (R12). They must leave or be removed first. |
| Q9 | The add-member picker searches users outside the project (org directory) | Allowed for project Managers only: 2+ characters, active non-Admin users, at most 20 results, name and avatar only. |
| Q10 | Audit trail for membership changes | Yes: `ProjectHistories`, write-only in PR2, read view later. |
| Q11 | Project rename / delete / archive; moving a task between projects | Rename only, in F12. Delete, archive and move-task are a later feature. |
| Q12 | Notify a user added to a project | No bell row in F12 (the project appears in the switcher). |
| Q13 | Keep the old routes during PR2→PR3 | Yes, bound to Default. PR3 removes them together with `RemoveLegacyTaskClaims`. |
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

   Mitigations: backup, the pre-count report, step-by-step `database update`, the M3 guard.
3. **Permission-token lag.** For ≤15 min after PR1 is applied, an Admin's old token still has task claims, and there is no revocation. After PR2, project rights never come from the token. A system-role change lags ≤15 min for `CreateProjects` only.
4. **Test fixture churn.** Every DB test that creates tasks now needs a project and memberships. Budget for it in PR2. Keep `[Collection(DatabaseCollection.Name)]` on every new class.
5. **Query cost.** A correlated `EXISTS` per task row on every query. It is covered by the unique `(ProjectId, UserId)` index and the new `(ProjectId, IsDeleted, Status)` index. Check `EXPLAIN` on the board query in PR2.
