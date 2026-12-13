import { lazy, Suspense } from 'react'
import { createBrowserRouter } from 'react-router-dom'

import { AppLayout } from './AppLayout'
import { HomeRedirect } from './HomeRedirect'
import { LegacyProjectRedirect } from './LegacyProjectRedirect'
import { ProjectIndexRedirect } from './ProjectIndexRedirect'
import { ReportsIndexRedirect } from './ReportsIndexRedirect'
import { RequireAuth } from './RequireAuth'
import { RequirePermission } from './RequirePermission'
import { RequireProjectPermission } from './RequireProjectPermission'
import { RequireTaskAccess } from './RequireTaskAccess'
import { AccountsPage } from '../features/accounts/AccountsPage'
import { BoardPage } from '../features/board/BoardPage'
import { ReportsSkeleton } from '../features/reports/components/ReportsSkeleton'
import { ReportsErrorBoundary } from '../features/reports/ReportsErrorBoundary'
import { LoginPage } from '../features/auth/LoginPage'
import { MyTasksPage } from '../features/my-tasks/MyTasksPage'
import { NotFoundPage } from '../features/not-found/NotFoundPage'
import { OverdueListPage } from '../features/overdue/OverdueListPage'
import { ProfilePage } from '../features/profile/ProfilePage'
import { ProjectGeneralPage } from '../features/projects/ProjectGeneralPage'
import { ProjectMembersPage } from '../features/projects/ProjectMembersPage'
import { ProjectSettingsLayout } from '../features/projects/ProjectSettingsLayout'
import { ProjectsPage } from '../features/projects/ProjectsPage'
import { TaskDetailPage } from '../features/task-detail/TaskDetailPage'
import { TeamCapacityPage } from '../features/team-capacity/TeamCapacityPage'

/**
 * Lazy (`React.lazy`) so `recharts` never enters the main chunk (§11.1) — the
 * only lazy-loaded route in the app; every other page above is a deliberate,
 * eager import (`frontend.md` §10 "lazy-load routes where the project does" —
 * this is the first place it does).
 */
const ReportsPage = lazy(() => import('../features/reports/ReportsPage').then((m) => ({ default: m.ReportsPage })))

/**
 * Routes are declared in one place. `/login` is the only public route; the
 * rest is nested under `RequireAuth` (`docs/features/f01-login.md` AC6–9) —
 * a guard, presentation only, since the API enforces every permission itself.
 */
export const router = createBrowserRouter([
  { path: '/login', element: <LoginPage /> },
  {
    path: '/',
    element: <RequireAuth />,
    children: [
      {
        element: <AppLayout />,
        children: [
          { index: true, element: <HomeRedirect /> },
          { path: 'profile', element: <ProfilePage /> },
          {
            path: 'accounts',
            element: (
              <RequirePermission permission="ManageUsers">
                <AccountsPage />
              </RequirePermission>
            ),
          },
          {
            element: <RequireTaskAccess />,
            children: [
              { path: 'projects', element: <ProjectsPage /> },
              // f12 §11: every project screen lives under `/projects/:projectId`. `AppLayout`
              // loads that project and renders Not found for an unknown, forbidden or
              // removed one before any of these mounts (R14), so none of them handles it.
              {
                path: 'projects/:projectId',
                children: [
                  { index: true, element: <ProjectIndexRedirect /> },
                  { path: 'board', element: <BoardPage /> },
                  { path: 'overdue', element: <OverdueListPage /> },
                  { path: 'team-capacity', element: <TeamCapacityPage /> },
                  // F09 Reports (`f09-reports.md` §11.1): `reports` redirects by the project
                  // permission, `reports/me` is open to every member, `reports/team` and
                  // `reports/members/:userId` need `ViewReports` in this project.
                  { path: 'reports', element: <ReportsIndexRedirect /> },
                  {
                    path: 'reports/me',
                    element: (
                      <Suspense fallback={<ReportsSkeleton />}>
                        <ReportsPage />
                      </Suspense>
                    ),
                    errorElement: <ReportsErrorBoundary />,
                  },
                  {
                    path: 'reports/team',
                    element: (
                      <RequireProjectPermission permission="ViewReports">
                        <Suspense fallback={<ReportsSkeleton />}>
                          <ReportsPage />
                        </Suspense>
                      </RequireProjectPermission>
                    ),
                    errorElement: <ReportsErrorBoundary />,
                  },
                  {
                    path: 'reports/members/:userId',
                    element: (
                      <RequireProjectPermission permission="ViewReports">
                        <Suspense fallback={<ReportsSkeleton />}>
                          <ReportsPage />
                        </Suspense>
                      </RequireProjectPermission>
                    ),
                    errorElement: <ReportsErrorBoundary />,
                  },
                  {
                    path: 'settings',
                    element: (
                      <RequireProjectPermission permission="ManageProjectMembers" redirectToBoard>
                        <ProjectSettingsLayout />
                      </RequireProjectPermission>
                    ),
                    children: [
                      { index: true, element: <ProjectGeneralPage /> },
                      { path: 'members', element: <ProjectMembersPage /> },
                    ],
                  },
                ],
              },
              { path: 'my-tasks', element: <MyTasksPage /> },
              { path: 'tasks/:id', element: <TaskDetailPage /> },
              // Pre-F12 URLs: kept working by redirecting into the last used project (or `/projects`).
              { path: 'board', element: <LegacyProjectRedirect /> },
              { path: 'overdue', element: <LegacyProjectRedirect /> },
              { path: 'team-capacity', element: <LegacyProjectRedirect /> },
              { path: 'reports', element: <LegacyProjectRedirect /> },
              { path: 'reports/me', element: <LegacyProjectRedirect /> },
              { path: 'reports/team', element: <LegacyProjectRedirect /> },
              { path: 'reports/members/:userId', element: <LegacyProjectRedirect /> },
            ],
          },
          { path: '*', element: <NotFoundPage /> },
        ],
      },
    ],
  },
])
