# TaskFlow UI design spec

Source of truth for the TaskFlow UI. Replaces `docs/ui/` and `docs/ui.md`.

- Design: "TaskFlow Wireframe" (Claude Design canvas), rebuilt in Figma: file `7SKbWcfT5dDQWebWUT4vzn`.
- Pictures: `docs/design/png/*.png` (2x). Static markup: `docs/design/html/*.html` (pixel reference, not production code).
- Tokens below are copied from the source artboard (`Main.dc.html`), not eyeballed.
- All artboards are 1440 x 900 unless stated. Sidebar 232.6 px wide, content starts at x = 260.6.

## 1. Figma frames

| Screen | Figma node-id | PNG | Features |
|---|---|---|---|
| Board (light) | `6-2` | Board-light.png | F01 F02 F03 F05 |
| Board (dark) | `9-2` | Board-dark.png | theme |
| Board + team popover | `11-2` | Board-team.png | F03 |
| Task detail | `8-2` | TaskDetail.png | F02 F05 |
| New task (modal) | `8-140` | NewTask.png | F01 |
| Assign picker | `7-121` | AssignPicker.png | F02 F03 |
| Blocked actions (3 dialogs) | `7-203` | BlockedActions.png | F01 F02 |
| Overdue list | `5-2` | OverdueList.png | F05 F03 |
| My tasks | `7-2` | MyTasks.png | F04 |

URL: `https://www.figma.com/design/7SKbWcfT5dDQWebWUT4vzn/?node-id=<id>`.
If Figma and this file disagree, stop and ask. If the Figma call limit is reached, use this file and the PNGs.

## 2. Design tokens

Map these to CSS variables in `FE/src/styles/tokens.css` and Tailwind v4 `@theme`. Do not hard-code hex in components.

### 2.1 Colors

| Token | Light | Dark | Use |
|---|---|---|---|
| bg | `#FBFBFC` | `#111114` | page background |
| side | `#F2F2F5` | `#0C0C0E` | sidebar, kbd chip |
| col | `#F3F3F6` | `#17171B` | board column, toolbar track |
| card | `#FFFFFF` | `#202026` | cards, panels, inputs |
| border | `#E3E3E8` | `#2D2D35` | all 1 px borders |
| text | `#18181D` | `#EDEDF0` | primary text |
| text-2 (body) | `#3D3E46` | `#D7D7DE` | descriptions, dialog body |
| muted | `#5E5F69` | `#A3A4AE` | labels, meta, icons |
| faint | `#A3A4AE` | `#80818B` | separators "—", disabled |
| accent | `#4F4FCC` | `#8B8BF5` | primary button, active state |
| on-accent | `#FFFFFF` | `#0E0E14` | text on accent |
| kbd-on-accent | `rgba(255,255,255,.18)` | `rgba(14,14,20,.16)` | key chip inside primary button |
| accent-soft | `#EBEBFA` | `#25253D` | active nav item, current step |
| accent-ink | `#3A3AA6` | `#C4C4FA` | text on accent-soft, links |
| danger | `#C42B33` | `#FF8C8C` | overdue text, "Full" |
| danger-soft | `#FFF3F3` | `#2B1A1D` | overdue chip, full row, drop zone |
| danger-border | `#F2C3C5` | `#5A2A30` | overdue card border |
| urgent | `#D92F37` | `#FF6B6B` | Urgent icon, full meter, avatar ring |
| high | `#C85A14` | `#FF9F5A` | High icon, "due this week" dot, Review icon |
| normal | `#8A8B96` | `#80818B` | Normal priority icon |
| meter-off | `#DEDEE4` | `#33333B` | empty capacity segment |
| success | `#1F7A4D` | `#5FD39A` | Done icon, "cleared" text |
| success-soft | `#E6F4EC` | n/a (not shown in dark) | "finished" dialog icon tile |
| warn-soft / warn-ink | `#FFF6EC` / `#8A3B0B` | n/a | "Sent back for rework" chip |
| dashed border | `#CFCFD6` | `#2D2D35` | placeholder / locked step / drop zone |
| overlay | `rgba(24,24,29,.32)` | n/a | modal scrim |
| side-panel (detail) | `#F5F5F8` | n/a | right properties panel on Task detail |

Avatar pairs (background / initials), assigned per person, index 0 to 5:

| # | Light bg / ink | Dark bg / ink | Person |
|---|---|---|---|
| 0 | `#FDE8F1` / `#8E1F52` | `#3A1D2B` / `#F7A8CB` | Lan, Vy |
| 1 | `#DDF3EE` / `#11604E` | `#133229` / `#7FDCC2` | Minh, Long |
| 2 | `#FDF0D5` / `#7A4B07` | `#3A2C12` / `#F3C77A` | Huy |
| 3 | `#E3EBFD` / `#1E3A8A` | `#1A2540` / `#A9C1FA` | Tuấn, Đức |
| 4 | `#EFE7FB` / `#5B2A86` | `#2B2140` / `#D3B8F7` | Mai, Thảo |
| 5 | `#E2F2DC` / `#2F5E1B` | `#1C2E17` / `#A8DB93` | Phương, Nam |

Real app: derive the index from the user id (stable hash mod 6). Initials: first letters, max 2.

### 2.2 Typography

Fonts: **Geist** (UI) and **Geist Mono** (ids, keys). Load from Google Fonts or self-host.

| Role | Size / weight | Where |
|---|---|---|
| Display | 30 / 600, tracking -0.6 | task title on Task detail |
| Greeting | 20 / 600, tracking -0.2 | My tasks banner |
| Section / breadcrumb | 15 / 600 (crumb parent 15 / 400) | topbar, "Activity" |
| Dialog title | 16 / 600 | modals |
| Body L | 14 / 400, line 22 | dialog body |
| Card title, row label | 14 / 500, line 20 | task title |
| Body | 13 / 400 | table cells, buttons 13 / 500 or 600 |
| Meta | 12 / 400 (500 or 600 for emphasis) | chips, hints, counts |
| Eyebrow | 11 / 600 uppercase, tracking +0.44 | "HAS ROOM · MOST FIRST", "AT CAPACITY" |
| Mono | 11 / 400 (13 on Task detail breadcrumb) | `TF-18` keys, `⌘K` |
| Avatar initials | 9 / 600 (11 for 26 px, 8 for tiny) | avatars |

### 2.3 Shape, spacing, elevation

- Radius: 3 (meter segment), 5 (kbd), 6 (chips, inner buttons), 8 (nav item, input, popover row), 9 (buttons, search, segmented), 10 (task card, dialog input), 12 (board column, panels), 14 (large cards), 16 (modal), full for avatars and pills.
- Spacing is mostly 4-based: 4, 8, 10, 12, 14, 16, 20, 24. Card padding 13 x 13, column padding 10, column gap 14 (column width 232.8), modal padding 20 to 23.
- Shadow, card: `0 1px 2px rgba(16,16,24,.06)` (light only; dark has none, uses border).
- Shadow, popover: `0 16px 40px rgba(16,16,24,.16)` light, `.55` black dark.
- Shadow, modal: `0 12px 32px rgba(16,16,24,.10)` (dialogs) and `0 24px 64px .24` (New task).

## 3. Shell (all pages)

- **Sidebar** (232.6 w, `side`, full height): logo tile 26 x 26 radius 7 accent with "T", team name 14/600. Nav items 34 high, radius 8, gap 10, icon 16: My tasks, Board, Team capacity. Active item: `accent-soft` bg, `accent-ink` text weight 500. "Views" eyebrow (12/400 muted), items with 8 px dot: Overdue (`urgent`, count), Due this week (`high`, count). Footer (49 high, top border): avatar 26, name 14/500, role 12 muted.
  - **Inbox removed, additive, 2026-11-13.** The nav item (and its unread-count badge), the `/inbox` route and `FE/src/features/inbox/` were removed — see point 5 below. A replacement is undecided (`docs/design/sidebar-inbox-replacement.md` has the open brainstorm/options, not a decision). The topbar notification bell (`NotificationBell`) was never the Inbox page and this removal does not touch it; its own disappearing-on-read bug was found and fixed separately, same task (§4 "Activity row" area / `docs/design/COMING-SOON.md`) — it now lists read and unread notifications, badge counting unread only.
- **Topbar**: breadcrumb `Team Alpha / Board` (parent 15/400 muted, current 15/600). Right: search box 260 x 36 (radius 9; grouped results, see §14 "Search"), primary button **New task** (110 x 36, radius 9). Early wireframe chips for the keys were dropped in F12 (no key badges).
- **Admin shell (F12 PR1, added 2026-12-11).** After F12 the Admin role holds account administration only (`ManageUsers`); every task, report, notification, time-log and picker route is a 403 for it. The shell is chosen by the token's permissions (`useHasPermission('ViewTasks')`, never a role-name string), so a session with `ManageUsers` and without `ViewTasks` gets: landing on `/accounts` after login and on `/` (`HomeRedirect`) instead of `/board`; a sidebar with the **Accounts** item only (no My tasks, Board, Reports, Team capacity, no "Views" block or Overdue); a topbar with the breadcrumb and theme toggle only (no search, no New task and `C` shortcut, no notification bell); and a redirect to `/accounts` from every task route (`/board`, `/my-tasks`, `/tasks/:id`, `/reports*`, `/team-capacity`, `/overdue`) through the `RequireTaskAccess` layout route, so no task page mounts. "Viewing now" presence lives on Board and Task detail, so it never renders for Admin and the hub connection never Joins a scope. The sidebar footer reads the signed-in user from `GET users/accounts` instead of the task roster. The profile menu, password change and theme toggle are unchanged. Manager and Member shells are unchanged. Approved visual target: `docs/design/mocks/f12-accounts-mock.html`.
- Task detail uses a back link `‹ Board / TF-7` and `J` `K` chips with hint "next / previous task".
- Pages: Inbox and Team capacity are linked in the nav but not designed here (Team capacity is only the popover).
- **Shell layout fix (additive, 2026-11-12, revised three times same day)** — the wireframe draws the shell but not its scroll/overflow mechanics, which broke at 1280x575 (sidebar and topbar scrolling away with the page, 5 fixed-232px columns overflowing a sidebar-width content area). Not shown in the PNGs, decided here; revised twice more the same day — first to a Jira-style fixed-276px-column board, then to this, the standing version, once a fixed column width was found to reintroduce exactly the horizontal-overflow problem the first pass already fixed, just at a different threshold width:
  - The whole shell is exactly the viewport height (`h-dvh`), no page-level scroll. The sidebar and a pinned topbar never scroll. On every page except Board/List, `<main>` is the one scrollable region. On Board and List, `<main>` itself does not scroll either — a **board area** below the (non-scrolling) toolbar is the one scroll region instead, so the toolbar is never more than a few pixels away from the columns.
  - Search and **New task** (and its `C`/`⌘K` shortcuts) moved out of `BoardPage`'s own toolbar into the shared topbar (`FE/src/app/Topbar.tsx`), so both work from every page, not only the Board. Breadcrumb current/parent segments per route: Board, My tasks, Inbox, Team capacity (no parent); Overdue ("Views / Overdue"); Task detail keeps its own back-link form (`‹ Board / #id`) instead of a breadcrumb.
  - **Board columns are `grid-cols-5` (`minmax(0,1fr)` tracks), not a fixed width** — they shrink and grow with the viewport, and the board area is `overflow-y-auto overflow-x-hidden`: no horizontal scrollbar at 640px and up, ever, at any of the five columns. Past ~2180px wide the row caps at that width and centres (`mx-auto max-w-[2180px]`), capping each column near ~420px instead of growing without bound on an ultra-wide monitor. Column/row gap scales with the viewport (`clamp(10px,1.5vw,16px)`) instead of a fixed `--space-4`. A column's own height always follows its card count and never scrolls internally; every column's background is stretched (grid's own default `align-items: stretch`, `min-height: 100%` via `min-h-full` on the row) to the board area's own height, even an empty or short column. Each column's header is `position: sticky; top: 0` against the board area (not `<main>` and not the column itself — the column is deliberately left `overflow: visible`, since any other value would make the column its own nearest scroll container and break the header's stickiness), opaque (`bg-column`) so a card never shows through it while scrolling.
  - **Below 640px, the board shows one status at a time** instead of a column row: a pinned tab bar (`role="tablist"`, one tab per status with its own icon + truncated label + count, arrow-key accessible) switches `grid-cols-1`'s single rendered column; moving a task is the card's existing "Move to …" button (drag was never the only path).
  - **`TaskCard` adapts to its column's own rendered width via a Tailwind v4 container query** (`@container` on `BoardColumn`, no new dependency) rather than a viewport breakpoint, since what matters is the column's width, not the window's: at 230px and up, full chip text and a 20px avatar; from 170px, the priority chip drops its text label (icon + `aria-label` only) and the avatar shrinks to 16px; below 170px the title also clamps to 3 lines instead of growing the card arbitrarily tall. Due/overdue chip text was already short ("14 Nov", "Overdue 5d") and is left as-is at every tier rather than adding an icon-only micro-state to a component shared with three other pages (`DueDateChips.tsx`) for a marginal gain.
  - The List view gets the same treatment minus the container queries: the toolbar stays with Board's, and the table (`table-fixed`, percentage column widths, wrapping cells instead of a hard `min-width`) needs no horizontal scroll at any width, with a sticky, opaque `<thead>`.
  - One thin, token-coloured scrollbar everywhere (`FE/src/styles/global.css`, `scrollbar-width`/`scrollbar-color` plus `::-webkit-scrollbar-*`, including `::-webkit-scrollbar-button { display: none }`) — no browser-drawn arrow buttons, same look in light and dark.
  - Every priority/due/overdue chip is `white-space: nowrap` and `shrink-0`; the chip *row* may still wrap a whole chip to a second line as a last resort, but a chip's own text never breaks mid-word.
  - **Avatar stack diameter is 28px, overlap -5px** (wireframe: 26px/-6px). The "clipped letter" look was never the text overflowing its own avatar's box — it was each avatar's own right edge, where the 2nd initial sits, being *painted over* by the next avatar stacked on top of it. -5px at 28px keeps that covering boundary clear of where the initials render, confirmed by measuring each avatar's own text run against its box (not just against its sibling).
  - **Collapsible sidebar** (not drawn in the wireframe — additive): a toggle button in the sidebar header collapses it to a 64px icon rail and back to 240px. Below 1100px wide it auto-collapses the same way, *unless* the user has clicked the toggle at least once, in which case that explicit choice (persisted in `localStorage`, `FE/src/app/useSidebarCollapse.ts`) wins over the width default on every width until toggled again; both honour `prefers-reduced-motion`. Collapsed nav items show a small dot badge instead of a count, and a hover/focus tooltip with the item's name. Below 601px the sidebar is not shown inline at all (not even collapsed) — it becomes an off-canvas drawer opened from a menu button in the topbar, with the same focus-trap/Esc/focus-return pattern every other dialog in this app already uses (`useDialogA11y`).

## 4. Components

- **TaskCard**: 212.8 w, `card`, radius 10, 1 px `border`, card shadow. Row 1: key (mono 11 muted) left, assignee avatar 20 right. Row 2: title 14/500 (wraps, line 20). Row 3: chips. Overdue or in-review-late card: border `danger-border`. Done card: opacity .85, title and meta `muted`, lock icon + "Locked", line "Approved by Minh · 16 Oct". Review card key reads `TF-9 · reviewer Minh`.
- **PriorityChip**: 21 high, radius 6, 1 px border, icon 12 + label 12/400. Icons: Urgent = filled red rounded square with "!"; High = 3 bars all `high`; Normal = 2 bars `normal`, third `meter-off`.
- **DueChip**: same shape. Plain date (`14 Nov`), "Due today" (text weight 500), "No due date" (dashed border).
- **OverdueChip**: `danger-soft` bg, no border, clock icon + "Overdue 2d", 12/600 `danger`.
- **ColumnHeader**: status icon 14 + name 13/600 + count 13/400 muted. Icons: Backlog dashed circle, Todo circle, In Progress half circle `accent`, Review 3/4 circle `high`, Done filled `success` check.
- **Segmented control** (Board | List): track `col`, 36 high, radius 9, active segment `card` radius 6 with shadow.
- **Sort button**: bordered, 36 high, icon + "Sort:" + value 500.
- **Filter pills** (top right of Board): `2 overdue` (`danger-soft`, clock icon) and `1 at capacity` (border `danger-border`, dot). Click filters the board.
- **AvatarStack**: 26 avatars, overlap -6, ring 2 px `bg` (ring `urgent` if the person is full), "+6" bubble, chevron opens Team popover.
- **CapacityMeter**: three 14 x 6 segments radius 3. Filled = `accent`, filled when full = `urgent`, empty = `meter-off`. Label `1/3` (12 muted) or `Full` (12/600 `danger`).
- **Popover (Team capacity)**: 340 x 467, radius 14, border, popover shadow. Header "Team capacity" + "In progress · max 3". Search "Find a teammate". Summary: **1** full, **2** almost full, **8** have room (numbers bold, `danger` for first). Rows 36 high, avatar 22, name 13, meter, label; full row has `danger-soft` bg. Footer link "Open Team capacity →" (`accent-ink`, 500).
- **Buttons**: primary (accent bg, 600), secondary (card bg, 1 px border, 500), ghost text. Heights 36 (toolbar), 40 (dialogs), 44 (Task detail primary). Primary may show a key chip (`⌘↵`).
- **Dialog**: 389 w, radius 16, border, shadow, padding 23; icon tile 32 x 32 radius 10; title 16/600; body 14 `text-2`; buttons 40 high; `Esc` chip after Cancel/Close.
- **WorkflowStepper**: pills 24 high radius 12 separated by "—". Past = `col`-ish grey pill + check; current = `accent-soft` + `accent-ink` 600; future = dashed pill (26 high).
- **Activity row**: avatar 20, **actor** 600, sentence 400, timestamp right (12 muted, format `15 Oct, 09:30`). System actor uses `danger-soft` circle with clock icon and `Overdue` in `danger` 600.

## 5. Screens

### 5.1 Board (`6-2` light, `9-2` dark)
Toolbar: segmented Board/List, Sort button, then (right) overdue pill, capacity pill, divider, AvatarStack, chevron. Five columns in order Backlog, Todo, In Progress, Review, Done, each 232.8 w, radius 12, background `col`; board may scroll horizontally (the last column overflows 1440).
Cards sort by priority then due date. Counts in headers. Done cards locked. Overdue card shows OverdueChip next to priority. In-progress column header shows `4` (limit is per person, not per column).
Data shown: TF-21, TF-22 (Backlog), TF-18, TF-15, TF-19 (Todo), TF-7, TF-11, TF-13, TF-16 (In Progress), TF-9, TF-12 (Review), TF-4, TF-2 (Done).

### 5.2 Team popover (`11-2`)
Board plus popover anchored under the avatar stack (top right, y = 121). Section 4 "Popover". Lists all 11 members ordered full first, then most load, then least. Page behind is not dimmed.

### 5.3 Task detail (`8-2`)
Two columns. Left (content max about 800): title (display), description 15/400 line 24, **Workflow** card (stepper, primary action "Submit for review" `⌘↵`, helper "The only next step from In Progress. A reviewer can send it back here for rework."), **Activity** list with header note "Permanent — entries can't be edited or deleted" (lock icon). Right panel 300 w `#F5F5F8`: Status, Priority, Assignee (+ "3/3 full" in `danger`), Reviewer, Due date ("19 Oct · 1 day overdue" `danger` 600, hint "Moving the date into the future clears the overdue flag."), Created ("14 Oct by Huy").
Keyboard: `J` next task, `K` previous task, `⌘↵` primary action.

### 5.4 New task modal (`8-140`)
Board dimmed (`overlay`), modal 620 x 652 at x = 293. Breadcrumb chip `Team Alpha › New task`, close X. Fields in order: Title (borderless large input), Description (optional, 88 high box), Priority (3 segmented cards: Urgent / High selected / Normal; label "Priority — decides where it sits on the board"), Due date (optional; hint "No date = never overdue, listed after dated tasks."), Reviewer, Assignee (optional; dropdown with avatar, name, "0/3 in progress"; hint "The picker lists people with the most room first. The 3-task limit applies when work starts (In Progress), not when a task is assigned."). Footer bar: "New tasks start in Backlog", Cancel, **Create task** `⌘↵`.
Selected option style: 1 px `accent` border + `#F7F7FE` bg.

### 5.5 Assign picker (`7-121`)
Left: card "Audit log export (TF-13)" row with current assignee chip, popover 362 w under it: search "Assign to…", eyebrow "HAS ROOM · MOST FIRST", rows (avatar 22, name, 3-segment meter, `n/3`), "+ 5 more with room", divider, eyebrow "AT CAPACITY", disabled row (avatar 60% opacity, "Lan · can't take more active work", `Full`). Selected row `accent-soft`.
Right: drag state. Todo column with dashed ghost slot; In Progress column highlighted `danger-soft` with dashed `danger-border`; dark tooltip (bg `#18181D`, radius 12) "Lan is full (3/3) / Drop to pick someone with room — Huy is free."; dragged card floats with large shadow.

### 5.6 Blocked actions (`7-203`)
Three dialogs side by side (each 389 w):
1. **Move it to Todo first**: "“Dark mode for board” is still in Backlog. Tasks move one stage at a time, so it goes to Todo before anyone can start it." Buttons **Move to Todo** / Cancel `Esc`.
2. **Lan is at capacity** (danger-soft icon tile): "Lan already has 3 tasks in progress. Pick someone with room for “Payment timeout on checkout”:" then inline picker (Huy selected "0/3 · most room", Minh 1/3), button **Assign to Huy and start**.
3. **This one's finished** (success-soft icon tile, lock): "“Seed demo users” was approved and is locked in Done. If it needs more work, a manager can reopen it." Buttons **Ask a manager to reopen** / Close `Esc`.

### 5.7 Overdue list (`5-2`)
Breadcrumb `Team Alpha / Views / Overdue`, segmented Board/List. Info card (1024 w, 67 h): "Checked automatically every night at 00:05. A task due today becomes overdue tomorrow. Finishing it, or moving the due date into the future, clears the flag." and "Last check: today, 00:05".
Group 1 **Overdue now** (count): table columns Task (key + title), Status, Priority, Due, Late by (`1 day` in `danger` 600, pill), Assignee (avatar + name). Caption: "Sorted like the board: priority first (Urgent → High → Normal), then earliest due date."
Group 2 **Due today — not overdue yet**: one row, Due "Due today, 20 Oct".
Group 3 **Flag cleared this week**: rows with "Was 3 days late" and result in `success` 600: "Cleared — moved to Done, 17 Oct" or "Cleared — due date moved 16 Oct → 27 Oct".
Timezone for "00:05" is `Workflow:TimeZone` (Asia/Ho_Chi_Minh). Dates are rendered in that zone.

### 5.8 My tasks (`7-2`)
Viewer is Lan (Member). Banner card (944 w): greeting "Good afternoon, Lan", sentence "You're at full capacity. Send something to review before picking up new work.", meter (3 red segments) + "3/3 in progress" (`danger` 700) + "0 slots free".
Section **In progress** (3) with "Most urgent first": rows (card, radius 14, 944 w, 65 to 66 high): priority icon, title 14/500, key mono, chips (OverdueChip, warn chip "Sent back by Minh for rework", plain "Due today", "Due 25 Oct"), action button right: **Submit for review** (primary on the first row, secondary on others).
Section **Up next** (1, half-width card 464 w): TF-18 "Todo · 22 Oct", button **Start** disabled style, note "Frees up when one of your 3 moves to Review." (Start is disabled while the user is at 3.)
Section **Review** — split into two, see §10 point 12 (additive, 2026-11-12, Review-grouping task): "Ready for you to review" (dashed empty card "Nothing to review right now") and "Your work in review" (dashed empty card "None of your work is waiting on a reviewer").
Footer strip: "You finished 2 tasks this week" + **Show**.

## 6. Business rules visible in the UI (must hold in the front end)

1. A person can have at most **3** tasks In Progress. Starting or dragging a 4th is blocked with the "Lan is at capacity" dialog and an inline picker of people with room. Assigning a Backlog or Todo task has no limit.
2. Tasks move **one stage at a time** (Backlog, Todo, In Progress, Review, Done). Skipping shows "Move it to Todo first".
3. Review can send a task back to In Progress (activity: "sent it back from Review to In Progress for rework"). Done is **locked**; only a manager can reopen.
4. Activity log is append-only. System events (OverdueMarked) show actor "System".
5. Overdue: no due date means never overdue; overdue is set nightly by the scan, cleared by finishing the task or moving the date into the future.
6. Sorting everywhere: priority (Urgent, High, Normal) then earliest due date; tasks without a date last.
7. Keyboard: `C` new task, `⌘K` search, `J`/`K` next/previous task, `⌘↵` primary action, `Esc` closes dialogs.

## 7. Things the design needs that the API may not provide yet

Check each against current endpoints before building the slice. Do not invent endpoints.
- Per-user in-progress count for the picker and popover (capacity list).
- `isOverdue` filter exists (F05). "Late by", "Was N days late", "Cleared ..." history rows need overdue-cleared events with the reason and dates.
- "Due today, not overdue yet" group on the Overdue page.
- "You finished 2 tasks this week", "Sent back by Minh for rework" (needs last transition and actor), reviewer on each task.
- Inbox count and Inbox page, Team capacity page, List view, search (`⌘K`) are only hinted at; confirm scope before building.
- Dark mode toggle: design exists for the Board only; derive the rest from the dark token column.

## 8. Build notes

- Tailwind v4 only; express tokens as CSS variables so dark mode is a class or `data-theme` switch on the root.
- Icons in the design are simple 24 px stroke icons (stroke 1.8 to 2.2, round caps). Use one icon set or inline SVG; do not add a new UI library without asking.
- Match pixel sizes in section 2 and 4 first, then verify by screenshot against the PNG for that screen. List remaining differences at the end of each slice.

## 9. Theming mechanism (carried over from `docs/ui.md`, decided 2026-11-01)

`FE/src/styles/tokens.css` stays the one source of truth for every value in section 2 — nothing here changes what a token resolves to, only how a component reaches it.

- **Setup**: `@import 'tailwindcss';` in `FE/src/styles/global.css` (the app's root CSS file, imported once from `main.tsx`), registered as a Vite plugin in `vite.config.ts`. CSS-first config (Tailwind v4 style) — no `tailwind.config.js`.
- **Token mapping**: `global.css`'s `@theme inline` block maps colours, shadows, radii and font families into Tailwind's theme namespaces, each entry pointing *at* the existing `--color-*`/`--shadow-*`/`--radius-*`/`--font-*` custom property (not a copy of its value) — e.g. `--color-bg: var(--color-bg);` generates the utility `bg-bg`, which still resolves through `var(--color-bg)` at paint time, so it repaints under `prefers-color-scheme` or `[data-theme]` exactly like a CSS Module rule did. Spacing (`--space-*`) and font size (`--font-size-*`) are **not** remapped into Tailwind's `--spacing-*`/`--text-*` namespaces — both are multi-value scales in Tailwind v4, and only reassigning the keys this app happens to use risked a silent mismatch elsewhere in that scale. Components reach those two token groups through Tailwind's arbitrary-value syntax instead: `p-[var(--space-3)]`, `text-[length:var(--font-size-sm)]`.
- **Dark mode**: `tokens.css` switches dark values two ways — `@media (prefers-color-scheme: dark)` (unless `[data-theme="light"]` overrides it back) and an explicit `:root[data-theme="dark"]` override regardless of the OS. `global.css` declares a `@custom-variant dark` that reproduces those same two rules, so a `dark:` utility only ever fires when a token's own dark value would also apply.
- **Conditional classes**: `clsx` (approved dependency, 2026-11-01), used in place of CSS Modules' multi-class template strings.
- **Import direction**: `FE/src/` is organized `app/` (router, providers, pages that compose features) · `features/<feature>/{components,hooks,utils}` (plus the feature's own page file(s) at its root) · `shared/{components,hooks,lib,utils}` · `api/` · `styles/`. Dependency direction is `shared → features → app`: a feature never imports another feature (compose multiple features together only in `app/`), and `shared/` never imports `features/` or `app/`. Enforced by `FE/.oxlintrc.json`'s `no-restricted-imports` overrides, scoped per folder.

## 10. Decisions overriding the wireframe (Gate A, approved 2026-11-08; §10.2–§10.6 superseded 2026-11-11, "UI complete" task; §10.10–§10.11 added 2026-11-12, layout-fix task; §10.12 added 2026-11-12, Review-grouping task)

Where this section disagrees with the Figma frames, the PNGs or sections 1–9 above, **this section wins**. Recorded because the Figma redesign was drawn without re-checking the already-decided F01 D5 contract and the current MVP scope. Points 2–6 below originally scoped work *out*; the 2026-11-11 task reopened them because the data each needs turned out to already be loadable client-side (same reasoning as point 9's My tasks), not because the backend contract changed. Superseded wording is kept, struck through in spirit, with the new ruling beside it — history isn't deleted, `docs/ui.md` citations rule (point 7) stays the same idea applied forward.

1. **No Reviewer field anywhere** (F01 D5 — no reviewer role; anyone but the current assignee may move a task out of Review). Drop it from the board card (`TF-9 · reviewer Minh`), the Task detail properties panel, and the New task modal's Reviewer dropdown. Task detail may show "submitted by `<name>`" derived from the existing F04 history (a `Review`-entering `StatusChanged` entry's actor) if that's cheap to read; otherwise leave it out rather than inventing a field. **Unchanged — still forbidden, this is the F01 D5 contract, not a scope call.**
2. **Assign picker — sort/disable reopened 2026-11-11.** Originally "visual re-skin only" (slice 3.5's "HAS ROOM · MOST FIRST" / "AT CAPACITY" grouping rejected 2026-11-05). Per-user in-progress counts are derivable client-side from the board's already-loaded `InProgress` column (same source as point 9) without any backend change, so the grouping and disabled "Full" rows in §5.5/§5.2 are back in scope. Carries the same pagination caveat as point 9: a person whose in-progress tasks aren't on the board's loaded page is undercounted. **Status: built 2026-11-11** — `AssignAndMoveDialog` (`Task.Move.AssigneeRequired`'s picker, always about to start the task) applies the grouping unconditionally; `AssigneePickerDialog` (Task detail's general reassignment) applies it only while the task being reassigned is currently `InProgress` (F02 D2 — reassigning a Backlog/Todo/Review/Done task has no capacity limit per F01 D1, so grouping/disabling there would misrepresent a rule that doesn't apply; that picker keeps its plain alphabetical list for the other four statuses).
3. **Team capacity — popover and page reopened 2026-11-11.** Originally deferred indefinitely ("needs a small read-only backend addition"). That turned out unnecessary: `GET /tasks/board`'s `InProgress` column already carries `assignee` per task, so a per-user count (`n/3`, "Full") is a client-side reduction over data already fetched for the board, combined with `GET /users` for the full roster (including people with zero in-progress tasks, who'd otherwise be invisible). No backend change. **Status: built 2026-11-11** — `/team-capacity` page (`FE/src/features/team-capacity/TeamCapacityPage.tsx`), the Board toolbar's `AvatarStack` + "`N` at capacity" pill, and `TeamCapacityPopover` anchored under the avatar stack (fixed, centered positioning below 601px so it never clips off-screen — the design's fixed 340×467 popover assumes desktop width).
4. **Overdue list — "Due today" reopened, "Flag cleared this week" stays out.** "Due today — not overdue yet" is answerable from the existing `GET /tasks` list (a non-overdue task whose `dueDate` is today) — no backend change. **Status: built 2026-11-11** — its own paginated fetch (`useDueTodayTasksQuery`, `GET /tasks?isOverdue=false`), not derived from the board cache; "Checked" progress is shown honestly (how many non-overdue tasks have been scanned so far), never claiming completeness beyond what's been fetched. "Flag cleared this week" and "Was N days late" still need an overdue-cleared history event carrying the reason and both dates, which `TaskHistoryEvent` does not have — genuinely blocked on a backend addition, stays out of scope (COMING-SOON.md, category B).
5. **Inbox, Team capacity page, List view, `⌘K` search — reopened 2026-11-11, no longer hidden.** All four were answerable from endpoints that already exist:
   - **Inbox** (`/inbox`, `FE/src/features/inbox/InboxPage.tsx`) — built 2026-11-11, listed both read and unread rows from the existing `GET /notifications`. **Removed 2026-11-13** (nav item, badge, route and feature folder) — a replacement is undecided, see §3's "Inbox removed" note and `docs/design/sidebar-inbox-replacement.md`. Not a scope cut: the "read it later" use case Inbox served has no replacement yet.
   - **Team capacity** — see point 3, built.
   - **List view** — built 2026-11-11 as a client-side re-render of the board's already-loaded columns as one flat, sortable-by-nothing-extra table (`FE/src/features/board/components/BoardListView.tsx`); no new endpoint, the Board/List segmented control just swaps the view of the same `useBoardQuery` data.
   - **Search (`⌘K`)** — built 2026-11-11 as a client-side quick-switcher over the board's loaded tasks; **rebuilt 2026-12-12** as the grouped topbar search (§14, "Search"): Tasks of the current project from `GET projects/{id}/tasks/search`, plus Pages and Projects matched in the client. The old "no search endpoint" note and the "may not be complete" note no longer apply.
   Keyboard shortcuts `C` (new task, Board), `J`/`K` (next/previous task within the current status column, Task detail), `⌘↵` (primary workflow action, Task detail) are added — built 2026-11-11. They are scoped to the page where their action already lives rather than lifted into a global command layer (that would need lifting the New-task dialog and its mutation out of `BoardPage`, a larger change not required by the brief).
6. **My tasks — "Sent back for rework" reopened, then reverted; "finished N tasks" stays out as a "Coming soon" stub.** The "Sent back by `<name>` for rework" chip was briefly built (`useSentBackBy`, reading each visible "In progress" row's own history) but that is one extra `GET /tasks/{id}/history` request per rendered row — an N+1 fetch pattern, even though bounded to ≤3 rows by F02's cap. **Reverted and reclassified category B** (`docs/design/COMING-SOON.md` B5): needs either a field already on `TaskSummary`/the board response, or a batch endpoint, not a per-row fetch. "You finished N tasks this week" (B2) needs a dated aggregate (count of a user's `StatusChanged → Done` events in the last 7 days) no endpoint returns — its footer strip is a real "Coming soon" stub (`MyTasksPage.tsx`, `—` placeholder, "Show" button, no API call). The TaskCard "Approved by `<name>` · `<date>`" line (§4) had the identical N+1 problem (`useApprovedBy`, one history request per visible Done card) — reverted the same way, back to the original "Locked · `<date>`" line, reclassified **B6**.
7. **Historical documents** (`docs/ROADMAP.md` per-slice rows, `docs/reports/*.md`, `docs/features/*.md`) keep their `docs/ui.md` citations as dated, point-in-time records — not repointed to `docs/design/SPEC.md`.
8. **`Task.Move.CapacityReached` stays a plain refusal, not §5.6's "Lan is at capacity" picker.** `docs/features/f02-capacity.md` AC22 requires the client to "show the right message and roll the card back" for this exact code. This is unchanged by the 2026-11-11 reopening of point 2: picker *grouping/disabling* (which rows are shown, in what order) is a presentation question; CapacityReached's refusal-not-reassignment behaviour is the signed-off AC22 contract and stays exactly as is. `Task.Move.AssigneeRequired` (no assignee at all) is unaffected and keeps its existing reassign-and-retry dialog.
9. **My tasks reads the board's already-loaded data, filtered client-side by the signed-in user's id.** `GET /tasks` has no `AssigneeId` filter (confirmed 2026-11-09) and still doesn't — no backend change in this branch. Known, accepted limitation: `GetBoard` caps each active column at `BoardColumnPageSize` (50) and only loads more once a column's own "Show more" is clicked, so a Todo-sourced "Up next" item beyond the first 50 team-wide active Todo tasks would be silently missing from My tasks. In-progress is unaffected (F02 caps any one user at 3, always within page 1). The same caveat now also applies to point 2 (Assign picker grouping), point 3 (Team capacity counts) and point 6 (Sent-back chip, N/A — that one reads per-task history, not a column): not fixed by client-side pagination-chasing — tracked as a documented limitation, not a bug.

10. **Pages use the full content width, additive, 2026-11-12.** Team capacity (560px), Inbox (720px) and My tasks (1000px) were each gated to a narrow hard `max-w` inside a ~1312px content area, leaving them visibly stuck in the top-left corner once the shell layout fix (above) made that content area's real width measurable. Every page now shares one frame: `mx-auto w-full max-w-[1680px]` (Board/List keep their own, wider `max-w-[2180px]` cap instead — five fixed-width-adjacent columns need more room than a single reading column does), with no cap at all below that width. Team capacity's single popover-style list became a `grid-template-columns: repeat(auto-fill, minmax(280px, 1fr))` card grid (same full-first ordering, same summary line above it) so the width is actually used, not just stretched; My tasks's three sections (In progress / Up next / Review) sit side by side at `min-[1100px]:grid-cols-3` instead of one stacked column; Task detail's `main` lost its own redundant `max-w-[800px]` (its flex-grow factor already wanted the space); Inbox needed no layout change, only the cap removed, since its rows were already full-width with a right-aligned timestamp. Overdue's and List's tables switched from a hard `min-width` (which forced a horizontal scrollbar below it) to `table-fixed` with percentage column widths and wrapping cells, so neither ever needs one.
11. **Board card action button, additive, 2026-11-12.** The wireframe draws no action button on a card at all (`docs/design/SPEC.md` §4's `TaskCard` — key, avatar, title, chips only); the "non-drag path" requirement (§5.1) still needs one. The first attempt (an absolute bar sliding up from the card's bottom edge) covered the chip row on hover, which is exactly the content it's supposed to coexist with. Standing version: a small round icon button (`→`) sits in the card's own first row, between the key and the avatar — reached by `opacity`/`pointer-events` on hover or focus-within (never `display:none`, so it stays keyboard-reachable), always shown on touch (`@media (hover: none)`). One legal move: the button acts directly (same `onMove` call every other path already used). More than one: it opens a small `role="menu"` popover (arrow keys, Enter, Esc, outside-click-to-close) listing each destination as a `menuitem` — modelled on `AvatarStack`'s own popover (click-outside + Esc), not a new pattern. No legal move: no button at all, same as before.

12. **My tasks's Review column splits into two sections, additive, 2026-11-12 (Review-grouping task).** The single Review list mixed two different things under one undifferentiated heading: tasks the viewer can act on (someone else's, per F01 D5) and tasks the viewer cannot (their own, waiting on someone else) — the latter had no action button and no label explaining why. Split into **"Ready for you to review"** (`item.assignee?.id !== userId` — F01 D5: anyone except the current assignee may move a task out of Review; this is explicitly *not* a designated-reviewer role, so neither this heading nor its subtitle "Anyone except the assignee can review." may imply one) and **"Your work in review"** (`item.assignee?.id === userId`, no action button, a "Waiting for a reviewer" status chip instead — the viewer is the one person who cannot act on this task). Same row style (`TaskRow`) as every other My tasks group; "Ready for you to review" additionally shows "Assigned to `<name>`" and reuses the Board card's own multi-destination menu (`CardMoveAction`, moved to `shared/components/` as its second use) when a task has more than one legal transition out of Review, instead of a single button. Client-side split over the same already-loaded `['board']` Review column — no backend change, same pagination caveat as point 9 (`reviewMayBeIncomplete`), plus its own local display cap of 5 rows with a "see all on Board" link when more rows are loaded than shown. Per-section empty states, dashed-border style per §5.8: "Nothing to review right now." / "None of your work is waiting on a reviewer."

13. **Board toolbar AvatarStack + "N at capacity" pill + Team popover removed, 2026-11-13.** Built 2026-11-11 (point 3, above), then found redundant on review: Team capacity already has its own page and this task's own toolbar popover duplicated it, and the avatar-ring styling made the stack look like live presence, which it never was (it was the same board-derived capacity count as the Team capacity page, not a "who's online" feed). Removed `AvatarStack.tsx`/`TeamCapacityPopover.tsx`; the toolbar's "N overdue" pill is unchanged. Replaced by `ViewingNowPlaceholder` (`FE/src/features/board/components/ViewingNowPlaceholder.tsx`): the signed-in viewer's own avatar only, in the same slot, labelled "Viewing now" — reserved for a real presence feature later, never a fabricated list of other users as "online" absent a live-presence source. Clicking it opens `ComingSoon` ("Live presence is coming soon.").

14. **"Flag cleared this week" removed for good, 2026-11-13** (§5.7 group 3, §7 bullet). Product-owner directive, not a deferral — no `OverdueCleared` event is ever built. Full rationale: [docs/features/f05-overdue.md](../features/f05-overdue.md) Revision R2.
15. **Inbox replaced by Activity, 2026-11-13.** "Activity" takes the "Inbox" slot in the sidebar nav, no counter; `/inbox` is removed entirely (no redirect). The bell keeps read history — unread shown bold with an accent dot, read shown muted, the badge counts unread only, plus "Mark all as read". Full contract: [docs/features/f04-activity-feed.md](../features/f04-activity-feed.md), [docs/features/f06-notification-history.md](../features/f06-notification-history.md).
16. **Board toolbar, 2026-11-13.** The AvatarStack + Team popover (point 3 above) is replaced by a presence stack showing who is currently viewing the board (Confluence-style) — [docs/features/f07-presence.md](../features/f07-presence.md). The Team capacity page itself is unchanged; its own capacity pill stays on the board. "Sort" becomes a real control (Priority · Due date · Newest) — [docs/features/f10-read-models-and-sort.md](../features/f10-read-models-and-sort.md) §1.
17. **Planning-rights fields, 2026-11-13.** Priority and due date are read-only (or hidden in the New task modal) for a caller without `PlanTasks` — Members no longer edit them. Task detail and the card menu gain a "Take over" action, and `AssignAndMoveDialog` becomes "Take it and start" (self only — a Manager cannot start a task for someone else either). Full contract: [docs/features/f01-workflow.md](../features/f01-workflow.md) Revision R2.
18. **Accent colour changed from purple to teal, both themes, 2026-11-21 (dark theme followed light theme the same day — SPEC.md and the proposal doc were updated once, at the end, not per intermediate step).** The wireframe's purple/indigo accent (`--color-accent` `#4f4fcc` light / `#8b8bf5` dark, and the matching `-hover`/`-soft`/`-ink` families, plus `--color-focus`) read too saturated/heavy on primary buttons in light theme — reported as feedback, not a contract defect — and once light theme moved to teal, keeping dark theme purple would have made the two themes read as different brand identities, so dark theme followed to the same hue family the same day. Full rationale, every option's contrast numbers, and both audits: [docs/design/accent-color-proposal.md](accent-color-proposal.md).
    - **Light theme:** `--color-accent #2f7f74` · `--color-accent-hover #256961` · `--color-accent-soft #e3f4f1` · `--color-accent-ink #1f5d55` · `--color-on-accent #ffffff` (unchanged) · `--color-focus #2f7f74`.
    - **Dark theme:** `--color-accent #39b3a2` · `--color-accent-hover #4fcab9` · `--color-accent-soft #163733` · `--color-accent-ink #6fe0cf` · `--color-on-accent #0b1f1c` (changed from `#0e0e14` — still dark text, measured: white-on-this-accent is only 2.58:1, fails AA; dark text is 6.64:1) · `--color-focus #39b3a2`. Dark's accent is deliberately lighter/more saturated than light's own, as a dark background needs.
    - Every accent-colour combination in both themes (button text, link text on every surface, focus ring, the selected-priority-card border/background, the sidebar logo tile, the selected sidebar nav item) was measured against real WCAG contrast and passes AA — see the proposal doc's two full tables (light theme's weakest case: focus ring on `--color-column`, 4.30:1; dark theme's weakest case: `accent` against `--color-surface-raised`, 5.83:1).
    - Changed in exactly one place each time (`FE/src/styles/tokens.css`'s light `:root` block, then both dark blocks — the `@media (prefers-color-scheme: dark)` block and the explicit `:root[data-theme='dark']` override, which must always match each other) — no component was touched for the colour itself in either pass; Avatar initials keep their own separate six-colour person-differentiation palette (`--avatar-{n}-bg/-ink`), deliberately untouched — that palette was never "the accent purple," it's a different token family for telling people apart.
    - Audited and fixed in the same pass (light-theme pass): four dialogs (`CreateUserDialog`, `TemporaryPasswordDialog`, `EditTaskDialog`, `ReopenDialog`) had a literal `rgb(16 16 24 / 40%)` overlay instead of the shared `--color-overlay` token — migrated to the existing `bg-overlay` utility. Re-audited for the dark-theme pass (both themes, every `.tsx`/`.ts`/`.css` file): no further hardcoded hex/`rgb()`/`rgba()` found outside `tokens.css`, except one documented, deliberately-left decoration (`rgba(255,255,255,0.18)`, a translucent "key chip" background on three accent buttons — renders correctly over any accent hue without its own token; see the proposal doc).
    - The teal sits only 22°/1.12:1 (light) and a comparable 1.38:1 (dark) from `--color-success` — audited every place success-green carries meaning in both themes (Done's filled-check icon shape, status text) and confirmed none relies on colour alone in either theme, but this is flagged, not dismissed; see the proposal doc for the suggested (unapplied) success-colour nudge.

**Slice order actually run 2026-11-11:** slice 1 — ComingSoon infrastructure + Inbox + Team capacity page + Board List view + search quick-switch + keyboard shortcuts (`C`/`J`/`K`/`⌘↵`); slice 2 — Board toolbar AvatarStack + "N at capacity" pill + Team popover; slice 3 — Assign picker HAS ROOM/AT CAPACITY grouping + Done card "Approved by" line; slice 4 — Overdue "Due today" + My tasks "Sent back for rework" chip. **Second pass, same day:** Done card "Approved by" and My tasks "Sent back by" were found to be N+1 fetch patterns on closer review and reverted (reclassified B5/B6); real "Coming soon" stubs were built for all 4 genuinely-blocked B items (flag-cleared-this-week, finished-this-week, last-check, the in-progress limit display); "may be incomplete" warnings (My tasks's own established pattern) were added to Team capacity and search. Category C (Reviewer field, CapacityReached picker — both contradicting a signed-off contract) remains out of scope, untouched.

## 11. Reports page (F09, added 2026-11-21 — replaces Activity, supersedes §10.15; revised 2026-11-22)

Contract: [docs/features/f09-reports.md](../features/f09-reports.md). Decision record: [ADR 0008](../adr/0008-reports-replace-activity.md). Not drawn in Figma; built from the tokens in §2 and the shell in §3. Where this section and f09 differ, f09 wins on data, this section on presentation.

**2026-11-22 revision (user request, simpler/easier to read):** the Cycle time trend chart is removed (its two numbers stay in the Speed card, §11.2 point 4); the filter bar is replaced (§11.2 point 2) with a fiscal-year select, a month select, a date-range popover and an automatic "Group by" granularity; Workload (load) is reported as **ticket counts**, never time-weighted averages (`avgInProgress`/`capacityUtilization` no longer exist, R8); the scorecard adds a one-line plain-English summary per card and a "% vs team average" comparison for count metrics (§11.2 point 4); the caveats panel is collapsed by default; "Tickets by priority" and member previous/next navigation are added (§11.2 point 6).

### 11.1 Navigation and routes
- Sidebar: **Reports** takes Activity's slot (same position, no counter), bar-chart stroke icon 16, visible to every role. Collapsed: tooltip "Reports".
- Routes: `/reports` → redirects to `/reports/team` with `ViewReports`, otherwise `/reports/me`. `/reports/me` (everyone). `/reports/team` and `/reports/members/:userId` are wrapped in `RequirePermission permission="ViewReports"` — without it they render the same `NotFoundPage` as `/accounts`. `/reports/members/{own id}` redirects to `/reports/me`. `/activity` is removed (falls to `*`), Inbox precedent (open question Q5).
- Breadcrumb: "Reports / Team", "Reports / Me", "Reports / {displayName}".
- The page is lazy-loaded (`React.lazy`) so the chart library never enters the main chunk. Suspense fallback = the page skeleton (11.6).

### 11.2 Layout (shared frame `mx-auto w-full max-w-[1680px]`, §10.10)
Top to bottom:
1. **Header row:** title "Reports" (xl/600) + subtitle (sm, muted) "{scope} · {from}–{to} · {granularity}". Right: **Export CSV** (secondary button, shown only with `ExportReports`; menu: Buckets · Members (team only) · Tasks).
2. **Filter bar** (replaced 2026-11-22): scope select (with `ViewReports`: "Team" + members, deactivated suffixed "· deactivated"), plus **previous/next member** arrows beside it at member scope (ends disabled, `aria-label="Previous member"`/`"Next member"`, steps through the `GET /reports/team` members list order, URL stays `/reports/members/:id`). **Fiscal year** select — "FY {year}" named by its *ending* year (`FISCAL_YEAR_START_MONTH = 7`, one constant, `FE/src/features/reports/utils/fiscalYear.ts`), options from the FY containing `dataAvailableSince` to the current FY. **Month** select — "All months" or one month of the selected FY, fiscal order (Jul..Jun). A **date-range popover** (button showing the resolved range, e.g. "Jul 1, 2026 - Today"; opens a panel with native From/To date inputs plus the six quick links This week/Last week/This month/Last month/This quarter/Last quarter; `useDialogA11y` — Esc closes, focus returns; not clipped at 390). Hand-editing the dates shows "Custom" in the FY and Month selects. **Group by** — Day/Week/Month/Quarter, chosen automatically from the range length (≤31 days Day, ≤92 Week, else Month) with manual override; Day disabled over 92 days. `to` is clamped to `today` (`GET /workflow`) and the range to 366 days before either request is sent. "Updated {HH:mm}" (from `meta.generatedAt`, local time) and "Data available since {date}" sit as small muted text under the controls. All of `from`/`to`/`granularity` live in the URL; `fy`/`month` are derived from them, never stored (a range matching neither shows "Custom").
3. **Caveats panel** (11.5), collapsed by default on every visit (changed 2026-11-22 — a one-line summary with an expand control; the sentences are unchanged, verbatim), `side-panel` background, radius 12, 13/400 `text-2`.
4. **Scorecard:** four cards (radius 14, `card`, 1 px `border`) grouped under small uppercase section labels DELIVERY / SPEED / RELIABILITY / QUALITY & LOAD, each with a headline number, a one-line caption ("tasks"/"tickets"/"on time") and a one-line plain-English summary generated from the data (`utils/scorecardSummary.ts`, e.g. "Finished 12 tasks", "Typically finished in 2d; most within 5d", "8 of 10 on time (80%)", "Worked on 4 tickets; 1 of 9 sent back (11%)"; nothing in the period → "No finished tasks in this period"; a low sample appends "(few data)"). **Delivery** (done; the Urgent/High/Normal split is hidden entirely when all three are 0). **Speed** ("Typical"/"Most within" — renamed from median/p85, title text explains the terms — cycle, lead and review wait, format "2d 4h"; review wait's own caption carries both "Time in the final review pass — not counted against cycle time" and the note that cycle time itself can include review wait — the old chart footnote moved here, 2026-11-22). **Reliability** (on-time rate, late, no due date, overdue marks). **Quality & load** (**tickets worked**, an integer count — not an average — plus rework rate, reopened after Done, take-overs taken/lost; "Average in progress"/"capacity utilisation" no longer exist, R8). In the member view, `done` and `ticketsWorked` additionally show a **"% vs team average"** badge (teal above, muted red below, an arrow icon, never colour alone — §11.3) when the caller holds `ViewReports`; every other "Team median {x}" line is unchanged. **No colour judgement** beyond that one badge (no red/green deltas elsewhere, no "above/below" words). No composite number anywhere.
5. **Charts** (each a `ChartFigure`, 11.4):
   - Member view: (a) On-time vs late per bucket — stacked bar. (f) **Tickets by priority** — stacked bar with counts and % of total (Urgent/High/Normal). "You vs team average" (replaces the old "Member vs team median" chart, 2026-11-22) — a small horizontal bar/table of percent differences for `done` and `ticketsWorked` only (never rates or durations), shown only with `ViewReports`; caption "Compared with the average member who delivered in this period." The Cycle time trend chart is **removed** (2026-11-22) — its numbers live in the Speed card instead.
   - Team view: (a), (f) for the pooled team. (d) **Workload heatmap** — member × week, each cell an integer ticket count (2026-11-22, replaces average in progress). (e) **Workload vs rework** — scatter, one point per member, x = tickets worked (integer), y = rework rate (fixed 0-100% axis, never auto-scaled). No "You vs team average" at team scope (a team has no single "you").
6. Widths. **1440:** scorecard 4 columns; (a)|(f) 2 columns; (d) full width; (e) alone or paired with "You vs team average" at member scope; chart plot height 280. **768:** scorecard 2×2; charts 1 column, height 260; filter bar wraps to two rows. **390:** everything 1 column, filter bar stacked; chart height 220; the heatmap scrolls horizontally inside its own container (`role="region"`, `aria-label="Workload heatmap"`, `tabIndex=0`) — the only horizontal scroll on the page, contained; first column (names) sticky.

### 11.3 Colour and encoding (tokens only, light + dark via `var()`)
| Element | Token | Non-colour cue |
|---|---|---|
| On time | `--color-accent` | segment order bottom; legend + table |
| Late | `--color-danger` | segment above on-time; legend + table |
| No due date | `--color-meter-empty` with 1 px `--color-border-strong` outline | top segment; legend + table |
| Low-sample point/bar | same hue, hollow marker / 40 % fill | "few data" in tooltip and table |
| Heatmap cell | `color-mix(in oklab, var(--color-accent) {10–90}%, var(--color-surface))`, 5 steps, scaled to the highest count on screen (2026-11-22 — no configured limit to divide by any more) | the integer ticket count printed in each cell |
| Scatter point | `--color-accent`; low-sample hollow | member initials as the point label at ≥ 768 |
| "% vs team average" badge (2026-11-22) | `--color-accent-ink` above, `--color-danger` below | an up/down/flat arrow + the signed percent, never colour alone |
| Grid/axes | `--color-border` / `--color-text-muted`, 11–12 px | — |
Teal accent vs `--color-success` is close (§10.18) — success green is **not** used in charts at all. Every encoding has a second, non-colour cue. Dark theme needs no extra code (SVG `fill`/`stroke` = `var(--color-*)`).

### 11.4 `ChartFigure` (accessibility pattern, every chart)
`<figure>` → `<figcaption>` (title 15/600 + one-sentence text summary, generated from the data, e.g. "12 of 15 finished on time (80%); 2 late; 1 had no due date."). Then the chart, with the SVG `role="img"` + `aria-label` = that summary, and Recharts' `accessibilityLayer` on (arrow keys move between buckets; the tooltip shows values, themed through tokens in both light and dark — `chartTheme.ts`). Then a **"Show table"** toggle (`aria-expanded`, `aria-controls`) revealing a real `<table>` with a `<caption>`, one row per bucket/member and every plotted number (percent and raw counts). Table rows carry a **"View tasks"** button — the guaranteed keyboard and screen-reader path to drill-down. Clicking a bar segment or point does the same with a pointer. `prefers-reduced-motion` → `isAnimationActive={false}`. The heatmap *is* a `<table>` (`<th scope="row">` names, `<th scope="col">` week labels), each cell a button "Lan, week of 2 Mar: 3 tickets worked" (2026-11-22 — an integer count, not an average).

### 11.5 Caveats copy (verbatim; panel collapsed by default on every visit, 2026-11-22 — see 11.2 point 3)
- **"Indicators, not verdicts."** Throughput and speed depend on task size, which TaskFlow doesn't record (no estimates or story points). Use these numbers to start a conversation, not to end one.
- **Who gets credit.** A finished task counts for whoever held it when it moved to Done — not whoever approved it. If someone took a task over, the person holding it at the end gets the credit; take-overs are shown separately.
- **Reopened work.** A reopened task stops counting as finished until it is finished again, then counts once — so earlier periods can change, including a period you've already looked at.
- **Time.** Times are wall-clock in {timeZone}, including nights, weekends and holidays. Weeks start on Monday.
- **Capacity.** Utilisation uses today's limit of {inProgressLimit}; if the limit changed during this period, older figures are approximate.
- **Data available since {d MMM yyyy}.** Nothing before this date was recorded.
- Small samples: any figure with `lowSample` shows a chip "Few data · {n}" (meta 12, `warning-surface`/`warning`) with title text "Based on only {n} — fewer than {smallSampleThreshold}; read with care." A `p85` that is null because n < threshold shows "—" with "Needs {smallSampleThreshold}+ tasks".

### 11.6 States
| State | Trigger | Shows |
|---|---|---|
| Loading | first fetch | skeletons: 4 scorecard cards + chart frames at final size (no layout shift) |
| Refetch | filter change | previous data dimmed 60 % with `aria-busy`, no skeleton flash |
| Error | `success:false` | inline card per failed query: message from `errorMessages.ts` for `errorCode`, "Try again" button; filters stay usable |
| No history at all | `dataAvailableSince = null` | empty card "No task history recorded yet. Reports appear once tasks start moving." |
| Range before data | every bucket `hasData:false` | "No data in this range. Data is available from {date}." + button "Start from {date}" |
| Partially before data | some buckets `hasData:false` | those buckets hatched in charts (`--color-dashed-border` stripes) and "—" in tables |
| Member with no activity | totals all zero / null | "No recorded activity for {name} in this period." (not an error) |
| Partial bucket | `isPartial` | axis label suffixed "*", footnote "* partial period" |
| Drill-down empty | 0 items | "No tasks for this selection." |

### 11.7 Drill-down
A `role="dialog"` side panel (480 w at ≥ 768, full screen at 390; `useDialogA11y`: focus in, Esc closes, focus returns to the trigger). Title "{metric label} · {name or Team} · {bucket range}". Rows: key (mono) + title (link to `/tasks/:id`; deleted tasks plain text + "deleted" marker, not linked), credited person (team scope), date (local "15 Oct, 09:30"), priority icon, due date, cycle/lead time. Offset paging "Show more" (30 per page). Scatter or heatmap name → navigates to `/reports/members/:userId`.

### 11.8 CSV export
Visible only with `ExportReports`. Fetched with the bearer token (`fetchAuthenticatedBlob` pattern), saved through an object URL with the server's filename. Busy state on the button. Errors through the same error-code copy.

### 11.9 Removed with Activity
`FE/src/features/activity/` (page, filter bar, row, hook and its test), `FE/src/api/activity.ts`, the `ActivityEntry`/cursor types in `FE/src/api/types.ts`, the three `Activity.GetList.*` entries in `FE/src/api/errorMessages.ts`, the Activity nav item, icon and breadcrumb. The Task detail "Activity" timeline (per-task F04 history) is **not** this feature and stays.


## 12. Review ownership, time log, bell events (F11, added 2026-11-23)

Contract: [docs/features/f11-review-and-time-log.md](../features/f11-review-and-time-log.md); [ADR 0009](../adr/0009-review-ownership-and-time-logging.md). **Supersedes §10.1** (a Reviewer field is now shown) and the §5.8/§10.12 subtitle "Anyone except the assignee can review." Where this section and f11 differ, f11 wins on data, this section on presentation. Tokens only (teal accent §10.18), light and dark through `var()`; every button is the shared `Button` (`FE/src/shared/components/Button.tsx`) — `primary` only for the one main action of a surface, `secondary` for row actions, `ghost` for tertiary, `danger` for delete confirmations.

**Amendment A1 (2026-11-26, ADR 0010):** Finish review / Mark Done / Step off review. **One primary per surface:** precedence Take review > Finish review > Mark Done > the forward move; every other move is `secondary`; Step off is `ghost`. A surface may have no primary. `⌘↵` binds to the surface's primary, if any.

### 12.1 Task detail
- **Properties panel (approved mock pass, 2026-11-26):** implements `docs/design/mocks/f11-ui-mock.html` ("PROPERTIES PANEL") as the visual target. Column widths 340–360px (was 260–300) so dates and names never wrap at the panel's own width; stacks under content at 390 (unchanged). 96px label column, 40px rows, one line each, hairline separators between rows (`border-t`, not a gap) — replaces the earlier plain-gap stack.
  - **Every "people" row — Assignee, Reviewer, Created — shares one shape: `[avatar 20] name` then trailing info**, never a row of its own without an avatar. Only a row's own text truncates (ellipsis + `title`); the avatar and name never reflow onto separate lines.
  - **Assignee**: avatar 20 + name, one line. Locked (Review/Done): name stays plain text (not the picker button) plus a small lock icon after it, `aria-label`/`title` "Locked while in Review" (Review only reads "in Review"; Done reads "Locked while Done").
  - **Reviewer** under Assignee: reuses the board card's avatar-ring indicator (`ReviewerAvatar`, in `shared/components/`, size 20 to match the Assignee avatar) instead of a filled text chip, followed by the name and a short status word *immediately after the name* — never colour alone (ring style + badge shape + the word all carry the state). The status word is prefixed with "· " (the same separator the Created row uses between name and date), and the name itself never carries `flex-1` — a stretched name used to shove the status word to the row's far right edge instead of right after the text (bug fix):
    - Review, no reviewer: empty dashed-ring slot + **"Needs a reviewer"** (`warning`, no "· " prefix — there is no preceding name).
    - reviewer set, `reviewCompletedAt` null: warning ring + name + **"· in review"** (`warning`).
    - `reviewCompletedAt` set: success ring + name + **"· reviewed"** (`success`).
    - "(deactivated)" muted suffix stays, next to the name. `—` when the task is outside Review (unchanged).
  - **Created**: creator's avatar (new — it had none before) + name + muted **"· {date}"** (e.g. "Huy Truong · Nov 5, 2026"), the same name-then-"· "-trailing-info shape as Reviewer. `Updated` stays date-only (no actor is tracked for it).
- **Workflow card actions** (server flags only):
  - `canTakeReview` → **Take review** (`primary`, `⌘↵`). Helper: "You'll be the only one who can finish or send it back."
  - Reviewer, not finished (`canFinishReview`) → **Finish review** (`primary`, `⌘↵`), helper "{holder} will be told they can mark it Done." · **Send back for rework** (`secondary`, from `allowedTransitions` InProgress) · **Step off review** (`ghost`, no dialog, no reason).
  - Reviewer, finished → line "You finished this review — {holder} can mark it Done." + **Send back for rework** (`secondary`). No primary.
  - Holder, finished (`allowedTransitions` has Done) → line "Reviewed by {name} — you can mark it Done" + **Mark Done** (`primary`, `⌘↵`).
  - Holder, not finished → line "In review by {name}" or "Waiting for someone to take the review". No action.
  - `canStepOffReview` and caller ≠ reviewer (Manager/Admin) → **Step off review…** (`secondary`) opening a dialog: title "Step {name} off this review?", body when finished "Their finished review will be discarded and the task will need a new reviewer.", required textarea "Reason" (≤ 500, counter, server `validates` under the field), buttons **Step off review** (`primary`) / Cancel `Esc`.
  - Move labels: Review→Done "Mark Done"; Review→InProgress "Send back for rework". The old "Approve", "Send back" and "Move to Done" labels are retired.
- **Time log panel** (below Workflow, above Activity), card radius 14. **Approved visual target: `docs/design/mocks/f11-timelog-mock.html`** (panel, Log time / Edit / Delete dialogs, 390 row wrap, dark and light); the bullets below are its behaviour:
  - Header "Time log" + totals line "Work 2h · Review 45m · Total 2h 45m" (zero → `0m`, never blank); expandable "By person" list (avatar 20, name, `Work 2h · Review 0m`, "(deactivated)" suffix).
  - **Log time** (`secondary`, shown iff `canLogWork || canLogReview`) opens a dialog (§4 Dialog spec, title "Log time"):
    - Kind segmented control (Work / Review). Only the allowed kinds are enabled; a disabled option shows a visible reason, "Only people who held this task can log work" or "Only someone who reviewed this task can log review time".
    - **Time spent**: one text input with a visible label "Time spent", `placeholder="e.g. 1.5, 1h30, 90m"`, `inputMode="text"`, `autoComplete="off"`, `maxLength={16}`, and helper text "Hours (1.5), hours and minutes (1h30) or minutes (90m)." Parsing follows f11 **R8a**. When the text parses, a muted line under the input reads "Logs {formatDuration(minutes)}" (e.g. "Logs 1h 30m"), in an `aria-live="polite"` region, so `1.5` is visibly confirmed as 1h 30m. Validation errors show under the field (`aria-invalid`, `aria-describedby`) on blur and on submit, never while typing:
      - `Client.TimeEntry.Duration.Required` — "Enter the time spent."
      - `Client.TimeEntry.Duration.Unparseable` — "Enter time like 1.5, 1h30 or 90m."
      - `Client.TimeEntry.Duration.OutOfRange` — "Enter between {min}m and {formatDuration(max)}." (from `limits`, today "Enter between 1m and 16h.")
      - `Client.TimeEntry.Duration.BareHoursTooLarge` — "{n} hours is over the {formatDuration(max)} limit. For minutes, type {n}m."
      These are client-side checks only. A server `Request.Validation.Failed` on `minutes` (which should not happen after a client pass) shows its `validates` message under the same field.
    - Date input (`max = today`, `min = max(today − maxBackdateDays, created date)`).
    - Note textarea (≤ 500, counter).
    - Submit **Log time** (`primary`): blocked while the duration does not parse, disabled with a spinner while in flight, and input kept on failure. The request body carries only the integer `minutes` produced by the parser. Server codes are mapped to the copy below.
  - **Edit entry** (overflow → Edit) opens the same dialog titled "Edit time entry". Kind is shown read-only as its chip (immutable, f11 R11). Time spent is pre-filled with `formatDuration(entry.minutes)` (`1h 30m`, `2h`, `45m`), and date and note with their stored values. Submit **Save** (`primary`) sends `minutes`, `workedOn`, `note`, `version`.
  - Entry list (paged 20, "Show more" `secondary`): row = avatar, name, kind chip (Work = `accent-soft`/`accent-ink` text "Work"; Review = `column` bg/`text` "Review"), duration, date `20 Nov`, note (2-line clamp, expandable), and for `canEdit`/`canDelete` an overflow menu (Edit / Delete). Delete confirms with a `danger` dialog "Delete this entry? It stays in the activity log." Empty: dashed card "No time logged yet."
  - Error copy: `FutureDate` "You can't log time for a future date." · `TooOld` "You can only log time for the last 30 days." · `BeforeTaskCreated` "That date is before this task was created." · `DailyLimitExceeded` "That would take you over 16 hours on {date}." · `NotHolder` "Only people who have held this task can log work on it." · `NotReviewer` "Only someone who reviewed this task can log review time." · `StatusNotAllowed` "Work can't be logged while the task is in Backlog." · `EditWindowClosed` "Entries can only be changed for 7 days." · `NotOwner` "You can only change your own entries." · `Conflict` "Someone changed this meanwhile — refreshed, try again."
  - Review codes:
    - `Task.TakeReview.AlreadyTaken` "{name} is already reviewing this." · `.ActorIsAssignee` "You can't review your own task." · `.Conflict`/`.NotInReview` "This task changed — refreshed."
    - `Task.FinishReview.NoReviewer` "Take the review first." · `.NotReviewer` "Only {reviewer} can finish this review." · `.AlreadyFinished` "This review is already finished." · `.Conflict`/`.NotInReview` "This task changed — refreshed."
    - `Task.StepOffReview.AlreadyFinished` "You've already finished this review. To change your verdict, send it back for rework." · `.NotPermitted` "Only the reviewer or a manager can step someone off this review." · `.ReasonRequired` "Give a reason." · `.NoReviewer`/`.Conflict`/`.NotInReview` "This task changed — refreshed."
    - `Task.Move.ReviewerRequired` "Take the review first." · `Task.Move.ActorNotReviewer` "Only {reviewer} can send this back." · `Task.Move.ReviewNotFinished` "The review isn't finished yet." · `Task.Move.ActorNotAssignee` on a Review→Done attempt: "Only {holder} can mark this Done." (other moves keep the existing copy).

### 12.2 Board card
- Review column: one reviewer indicator after the assignee avatar, same slot, 18px (matches the assignee avatar) — **no chip text at any width** (revised 2026-11-26: the earlier text-chip design, hidden below 170px, read as too wordy and its label collided with the card's own corner badge at 1440px). Three states, `ReviewerAvatar`:
  - no reviewer → an empty circle slot (no image/initials), dashed `--color-text-muted` ring, eye-off corner badge. `aria-label` "Needs a reviewer".
  - in review → reviewer's avatar, solid `--color-warning` ring, eye corner badge. `aria-label` "In review by {name}" (append " (deactivated)" for a deactivated reviewer).
  - finished → reviewer's avatar, solid `--color-success` ring, check corner badge. `aria-label` "Review finished by {name}" (append " (deactivated)" for a deactivated reviewer).
  State is never colour alone: badge shape and ring style (dashed/solid) both change with it too. The accessible name doubles as a tooltip, shown on hover and keyboard focus, dismissible with Esc.
  The card action (§10.11, `CardMoveAction`) offers **Take review** when `canTakeReview` and **Mark Done** when `allowedTransitions` has Done; drag Review→Done follows `allowedTransitions` (D10) unchanged.
  The board card uses this avatar-ring indicator; the Properties panel and My tasks follow the approved mock instead (`docs/design/mocks/f11-ui-mock.html`, §12.1/§12.3).
- Done column: unchanged (`Locked · date`). Showing "Approved by {reviewer}" is out of scope (COMING-SOON B6 stays).

### 12.3 My tasks
Every row in every section (In progress, Up next, Ready for you to review, Your reviews, Your work in review) follows the approved mock's row shape (`docs/design/mocks/f11-ui-mock.html`, "ROW"), replacing the two-line layout from the previous pass (that "fix" — actions on their own full-width line below the title — made every row tall and its text cramped). **The overflow menu below reopens a question Part A had settled the other way** ("no overflow menu, as approved in Part A," `docs/prompts/f11-frontend-lead.md`) — the user re-approved it after review, given a real overlap bug the plain-button layout could not otherwise fix cleanly:
- **Row = a 3-column grid `[avatar 32 | title + one meta line | actions]`**, actions on the *same* line as the title (not below it), column gap 12px, row padding 12/16, `min-height` 64px (not a fixed height — a row with no room for its actions on one line wraps its own actions onto a second line rather than squeezing the title, see below). No priority icon in the row (dropped — the mock doesn't carry one; priority still shows in the Board card and the task-detail Properties panel).
- **Title**: `{title} #{id}` (id muted, smaller), one line, truncates. **Meta**: one muted 12px line, 4px below the title, parts joined with " · " — an overdue part ("Overdue 11d") in the danger colour, else a plain due date ("Due Nov 30") or nothing when there's no due date; "Assigned to {name}" appended the same way for the Review sections (the other sections are always the viewer's own task and skip it).
- **Actions column** is `auto`-sized and anchored to the grid's end — never `flex-1` — so it can never squeeze the title column to nothing (the "title squeezed to one letter, buttons overlapping it" bug this pass fixes). A long status chip next to a button is capped and wraps onto its own second action-line rather than reclaiming title width. Below `sm` (390, phone) the grid drops to 2 columns and the actions cell spans both on its own second row — the mock's row targets a ~980px two-column layout, not a 390px single column, and one line at that width leaves too little room for a title next to even one action.
- **In progress / Up next**: unchanged compact single button (Submit for review / Start), from `allowedTransitions`, `secondary`.
- **Ready for you to review** reads `GET /tasks?reviewQueue=true` (server-paged, first 5 + total; "see all" → Board), not the board cache filter — the "may not be complete" note is dropped for this section only. Each row: **Take review** (`primary`). Subtitle: "Unclaimed reviews — take one and it's yours."
- **Your reviews**: unfinished rows → **Finish review** (`primary`) + a "⋯" **overflow menu** ("More actions") with "Send back for rework" and "Step off review" — replaces the earlier three look-alike buttons (two buttons plus Finish review all fighting for the same line; the mock's own proposal, reverted once already after Gate 1b, now reinstated because it's what actually fits). Finished rows → chip "Finished · waiting for {holder}" (`success`) + the same menu with "Send back for rework" only (no Step off — a reviewer who already finished can't step off, ADR 0010). Empty: "You're not reviewing anything." The menu follows the same accessible popover pattern already used twice in this codebase (`CardMoveAction`, `SortMenu`): `role="menu"`/`"menuitem"`, arrow-key roving focus, Esc closes and returns focus to the trigger — pulled into one generic `OverflowMenu` (`shared/components/`) for this, its first use outside a move list.
- **Your work in review**: chip "Waiting for a reviewer" / "In review by {name}" (`warning`) / "Reviewed by {name} — ready for Done" (`success` — was incorrectly the same `warning` colour as the other two states before this pass). Finished rows also get **Mark Done** (`secondary`, the row action) from `allowedTransitions`, next to the chip.

### 12.4 Bell
- Row text (actor = `userLabel`, title in quotes, bold if unread):
  - ReturnedForRework — "“{title}” was sent back for rework by {actor}" (unchanged)
  - Assigned — "{actor} assigned you “{title}”"
  - Reopened — "{actor} reopened “{title}”" + second line, muted, 2-line clamp: "Reason: {reason}"
  - ReviewTaken — "{actor} is reviewing “{title}”"
  - ReviewCompleted — "{actor} finished reviewing "{title}" — you can mark it Done" (A1; the em dash is literal)
  - unknown future value — "“{title}” was updated"
- **Pinned review-queue row** at the top of the panel when the caller holds `ReviewTasks` and the queue count > 0: icon + "{n} task(s) waiting for review" → link `/my-tasks`. Not a notification row: no unread dot, not marked read, **not in the badge**. Count from `useReviewQueueQuery` (`['board','review-queue']`, `length=1`, `refetchInterval 30_000`).
- Empty states: no rows and no queue → "You're all caught up." · no rows but queue > 0 → only the pinned row + "No other notifications."
- Badge: unread stored notifications only (unchanged F06 D4).

### 12.5 Accessibility
Every action is a real `<button>` with a visible label; icon-only reviewer badge/chip carry `aria-label`. Dialogs use `useDialogA11y` (focus in, Esc, focus return). Success/failure announced through the existing `MoveToast` live region. Kind and status chips always carry text. Touch targets ≥ 44 px at 390. Numbers in totals right-aligned in the by-person list. Review chips always carry icon + text; colour is never the only signal. `success` on `success-surface` must meet 4.5:1 in light and dark (verify with the token values). Mark Done / Finish review results are announced via `MoveToast`.

### 12.6 Widths
- **390:** properties panel stacks under content; Time log rows wrap (name + duration on line 1, date + note on line 2); dialog full-width minus 16 px; board shows one column (tab bar, §3) and the card's Take review is in its action menu. Workflow card actions wrap, primary first, every target ≥ 44 px. My tasks rows stay on one line (the approved My tasks mock, §12.3); only at 390, where the one-line row does not fit, they use the two-row layout with the actions on a second row. The board card's Mark Done sits in its action menu.
- **768:** two-column task detail collapses to one; My tasks sections stacked.
- **1440:** layout as §10.10; My tasks shows four sections in the existing 3-column grid (Review sections stacked in column 3).
- **768 / 1440 (A1):** unchanged layout. Verify the three review chips in light and dark at all three widths.

Verify light and dark at each width.

### 12.7 Token addition (A1)
`--color-success-surface`: light `#e8f5ee`, dark `#16301f` (proposed; contrast to be verified, needs Q6 sign-off). Added to all three token blocks of `tokens.css` (light `:root`, `@media (prefers-color-scheme: dark)`, `:root[data-theme='dark']`) and mapped in `global.css` `@theme inline` as `success-surface`, following the existing token-mapping mechanism (§9).

## 13. Accounts (Admin, F12 PR1, added 2026-12-11)

Approved visual target: `docs/design/mocks/f12-accounts-mock.html` (dark and light). Route `/accounts`, gated by `RequirePermission permission="ManageUsers"`. Source: `GET api/v1/users/accounts` (every non-deleted account, deactivated included, ordered by userName; error `User.Accounts.Exception`), not the task-side `GET users`, which is a 403 for Admin. Every account mutation invalidates the `['accounts']` query.

- **Filter chips** above the table: All / Locked / Deactivated, each with its count over the loaded list (zero prints as 0), filtering client-side. Locked uses the `warning` colours (text, and `warning-surface` when selected); the selected All/Deactivated chip is `accent-soft` / `accent-ink`. An empty filter keeps its frame as a dashed box: "No locked accounts." / "No deactivated accounts."
- **Columns** Account (avatar 28, name 600 with "(you)" on the own row, `@userName` muted; a deactivated name is muted) · Role (select, unchanged) · Status · Actions.
- **Status** is decided by the server flags: **Active** (`success` badge) / **Deactivated** (`danger` badge) as before. A locked account (`isLockedOut`) shows a `warning` badge with the lock icon and "Locked until {local time}" (`lockoutEnd` is UTC and only formatted: `HH:mm` when it is today, `d MMM, HH:mm` otherwise) and the muted line "Too many wrong passwords". An unlocked account with `accessFailedCount > 0` shows the muted line "{n} failed sign-ins". The client never derives lock state from the clock.
- **Actions**: **Unlock** (primary) only on a locked row, then Reactivate (deactivated rows only), Reset password, Deactivate (active rows only; disabled with the tooltip "You cannot deactivate your own account" on the own row). Unlock calls `PUT api/v1/users/{id}/unlock` (no body, keeps the password) and toasts "Unlocked @{userName}. They can sign in again with their current password." Errors: `User.Unlock.NotFound` ("This account no longer exists."), `User.Unlock.Conflict` (someone else changed it; the list is refetched and the copy says so), `User.Unlock.Exception`.
- **Locked row** has a faint `warning-surface` tint (35%) across the row; at 390 the card border is `warning`.
- **States**: loading ("Loading accounts…"), error (danger panel, mapped copy, Try again), no accounts, success. Empty-because-filtered is the dashed box above.
- **Widths**: the table at 601 px and up (columns 26 / 17 / 25 / 32 %, select capped at 128 px); below 601 px each row is a card (same `<table>` elements restyled): identity and role select on the first line, status (badge, then the muted line), then the actions with the primary action first. Touch targets 44 px at 390.
- **Accessibility**: filter chips are buttons with `aria-pressed` in a labelled group; the lock badge always carries the text "Locked", colour is never the only signal; toasts use the existing `MoveToast` live region.
- **Deviations from the mock**: the avatar keeps the app's flat palette (the mock's gradient circles are not an app style); the lock badge uses the app's SVG lock icon, not the emoji; the toast is the existing bottom-right `MoveToast`; column widths 26 / 17 / 25 / 32 instead of 30 / 14 / 24 / 32 so the role select is not clipped at 768. `--color-warning` text on `--color-warning-surface` is about 3.9:1 in the light theme (the mock uses a darker amber); a darker warning text token is proposed, not added here.

## 14. Projects UI (F12 PR3, added 2026-12-12)

Approved visual targets: `docs/design/mocks/f12-projects-shell-mock.html` (the app shell: top bar, sidebar, Projects and My tasks pages, drawer; dark and light) and `docs/design/mocks/f12-projects-mock.html` (dialogs, Members tab, Settings, chips, Accounts wording; dark and light, 1440 / 768 / 390). Each approved mock wins over this section where they differ; for the shell and layout the shell mock supersedes the first mock (it replaces the sidebar switcher box and the Projects table); behaviour and contract are in `docs/features/f12-roles-and-projects.md` §3, §4.4, §11 and ADR 0011.

- **Top bar** (full width, every role; Azure DevOps and Jira style): the sidebar toggle at the far left (desktop: collapse to the icon rail and back, remembered; 390px: opens the drawer), the TaskFlow logo and name (the "Steps" mark on the accent tile, `AppLogo`, a link to `/projects`), then the breadcrumb `/ [Project ⌄] / Page`. The project crumb is the **switcher**: its menu lists **only my projects** (tile, name, role chip), highlights the current one and scrolls when the list is long (max height about 320px); there is no "All projects" row (that is in the sidebar) and no "New project" row (that is the **Create project** button on the Projects page, `CreateProjects` only). On `/projects` and `/my-tasks` the breadcrumb is `TaskFlow / Projects` and `TaskFlow / My tasks`. Right side: Search (placeholder "Search or jump to…"; Ctrl/Cmd+K focuses it, with no key badge drawn) and **New task** (a leading Lucide `plus` icon and the label; the C shortcut still works, with no badge; icon only with an aria-label at 390px) whenever there is a project to act on, the bell and the avatar menu. There is **no My tasks link** and **no theme button** in the top bar.
- **Avatar menu** (Jira style, shell mock section 9): a header card (avatar, display name, @username), then **Profile** (Lucide `user`), **Theme** (`sun-moon`, with a chevron), a hairline, **Log out** (`log-out`). The Theme row opens a flyout to its left (below it at 390px) with radio rows Light / Dark / System, the current one selected; hover, click, ArrowRight, Enter or Space opens it; ArrowLeft or Esc closes only the flyout and returns focus to the Theme row, a second Esc closes the menu and returns focus to the avatar; picking a mode applies it, saves it (`taskflow:theme`; System removes the choice and follows the OS) and closes both. This is the only theme control, for every role. Icons share the sidebar's size and stroke (`LineIcons`).
- **Primary create buttons** carry the same leading `plus` icon: New task (top bar, and the empty Board), Create project (Projects page header and empty state), New account (Accounts), Add member (Members page header and empty state). Dialog submit buttons, secondary and destructive buttons do not.
- **Search** (top bar, non-Admin, shell mock section 12, rebuilt 2026-12-12): one box, placeholder "Search or jump to…", `Ctrl/Cmd+K` focuses it (no key badge). Results open in a listbox in three groups, each shown only when it has rows. **Tasks in <current project>**: the project in the URL, else the sticky last-used one; hidden when there is none. Asked of `GET projects/{id}/tasks/search?q=&limit=5` after 250 ms of no typing and from 2 characters, the previous request cancelled when the term changes; rows show `#id`, the title and a status chip (no project chip); title and `#id` only, no assignee matching; a "Searching tasks…" row while waiting, "Tasks could not be searched. Try again." on an error (never the raw code), and a not-found answer (membership changed) reads as no results and refreshes the projects list. **Pages**: the current project's Board, Overdue, Team capacity, Reports, Members and Project settings (Manager only, as in the sidebar) with the project name as a muted suffix, then My tasks and All projects; matched on the label. **Projects**: my projects from the list the switcher caches, with "Switch project" and the role chip; picking one opens its Board and remembers it as the last project, like the switcher. Pages and Projects match from the first character. Matching letters are bold. Combobox + listbox with `aria-activedescendant`; focus stays in the input. ArrowUp/ArrowDown move across groups and wrap, the first row is highlighted, Enter opens it, Esc clears and closes (a second Esc leaves the box), Tab closes. "No results" when all groups are empty. At 440px and below the box is hidden, as before (no search-icon overlay).
- **Browser tab title:** `Page - Project - TaskFlow` inside a project page, `Page - TaskFlow` elsewhere (Home, Profile, Accounts).
- **390px:** the top bar is the menu button, the mark and a compact project crumb (search is hidden at 440px and below; New task is a "+" button). The drawer has the same content and order as the sidebar (project block, nav, hairline, My tasks, All projects, Project settings); the theme is in the avatar menu; Admin: Accounts only. Esc, the close button or the overlay closes it.
- **Routes:** `/projects`, `/projects/:projectId/{board, overdue, team-capacity, reports/{me,team,members/:userId}, settings/members}`, `/my-tasks`, `/tasks/:id`, `/accounts`, `/profile`. Unknown or forbidden `:projectId` renders Not found. Legacy `/board`, `/overdue`, `/team-capacity`, `/reports...` redirect to the last used project's route, or `/projects`.
- **Gating inside a project** uses `myPermissions` from `GET projects/{id}`; system gates (`ManageUsers`, `CreateProjects`) stay on the token.
- **Project chip** on My tasks rows and bell items: one neutral chip, same colour for every project, links to that project's board.
- **Pages:** `/projects` has the title "Projects", project cards (tile, name, description, my role chip, "N members · M open") and Create project with `CreateProjects` (empty state for a user with no project); there are no tabs. `/my-tasks` has the title "My tasks", my work across projects, project filter chips ("All projects" default; `?project=<id>`, part of every query key) and the neutral project chip on each row.
- **Admin:** the sidebar is Accounts only; the top bar is the toggle, logo and name, and the avatar (no theme button, no switcher, no search, no New task, no bell). Accounts carries the sole-manager wording (spec §11).
- **Project settings:** two tabs for Managers, **General** (edit name and description; same limits as create, 100 and 1000) and **Members**. The settings routes (`settings`, `settings/members`) are the Manager's: a Member who types the URL is redirected to the project's board (no error page). The server still lets any member call `GET projects/{id}/members` (pickers need it); only the page and the nav item are hidden. "Leave project" sits on this page for a Manager, under the title, and for every role in the project card's ⋯ menu on `/projects`; the confirmation is the existing one. For the only Manager it is disabled everywhere, with "You are the only Manager. Make someone else a Manager before you leave." as visible text under the button (left aligned, about 300px wide, balanced wrapping).
- **Sidebar, on every page for a non-Admin** (216px; 60px collapsed to icons with tooltips, no tile): the project block (tile, name, my role), Board, Overdue (count, in the danger colour; the item has the Lucide `clock` icon like the others), Team capacity, Reports, and Members (Manager only), each from the project's `myPermissions`; a hairline; **My tasks** and **All projects** (`/projects`), with no heading; "Project settings" (Manager, Lucide `settings` gear) pinned at the bottom (a Member has no bottom area). The only collapse control is the top bar toggle. No brand, no switcher box, no profile block (the avatar menu has it), no "Select a project" state, no count badge on My tasks. The project is **sticky**: the one in the URL, else the last used (per user, local storage). Opening My tasks, All projects or Profile keeps the block; it is not the breadcrumb or the tab title there. A user with no project sees only My tasks and All projects. A remembered project that is no longer mine is forgotten.
- **Accounts wording** (spec §11): the Deactivate confirmation and the "Only manager of N project(s)" tag as in the approved mock. The button next to the hint is labelled **Reactivate** (the mock says "Activate"; the app and its tests already use "Reactivate").
- **Admin detection** on the client is the token permission `ManageUsers` (the Admin holds only that among the system gates).
- **Keyboard and layers:** the toggle, the switcher and the avatar menu are keyboard operable (the toggle has `aria-expanded` and `aria-controls`); menus open with Enter or Space, arrows/Home/End move, Esc closes and returns focus, Tab closes; if the switcher is opened before the project list loads, focus moves to the current project when the list arrives (unless the user has already moved). Esc closes only the topmost layer (a menu, then a dialog, then the drawer).

**Backlog / known limits**
- Admin is detected by `ManageUsers`. This is fragile: if another role is ever given `ManageUsers`, that user would get the Admin shell. Revisit with a dedicated system-role claim.
- The first approved mock still shows the My tasks count badge, "Activate", the sidebar switcher box and a Member nav without Team capacity and Reports; the shell mock supersedes the shell parts; the owner will update the mocks.
- Shell mock differences accepted: project tiles all use the accent colour (the mock's second tile is blue); the 390px drawer's project tile is not a switcher (the top-bar crumb switches); a Member's sidebar has no Project settings (the mock's Member view still draws it; it is a Manager page); the avatar flyout has no preview thumbnails (optional in the mock); Members opens `settings/members` for Managers only.
