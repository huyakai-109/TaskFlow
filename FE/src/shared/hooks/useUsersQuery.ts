import { useQuery } from '@tanstack/react-query'

import { getUsers } from '../../api/users'

/**
 * `GET /users` — the roster behind every assignee picker (`docs/features/f02-capacity.md`
 * T4). Replaces `useKnownAssignees`'s board-derived stopgap now that the
 * endpoint exists (slice 3.3): everyone is listed, not only people already
 * assigned to a visible task.
 */
export function useUsersQuery(options: { enabled?: boolean } = {}) {
  return useQuery({
    queryKey: ['users'],
    queryFn: ({ signal }) => getUsers(signal),
    // f12: the shell passes `enabled: false` for a session without ViewTasks (Admin), whose GET /users is a 403.
    enabled: options.enabled ?? true,
  })
}
