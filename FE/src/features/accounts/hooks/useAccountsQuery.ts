import { useQuery } from '@tanstack/react-query'

import { getAccounts } from '../../../api/users'

export const ACCOUNTS_QUERY_KEY = ['accounts'] as const

/**
 * `GET /users/accounts` (f12 G1) — the Admin account list, with lockout
 * state. A different cache entry from `['users']` (the task-side roster,
 * which Admin can no longer read). `enabled` lets the shell reuse it for the
 * signed-in user's footer without firing it for anyone else.
 */
export function useAccountsQuery(options: { enabled?: boolean } = {}) {
  return useQuery({
    queryKey: ACCOUNTS_QUERY_KEY,
    queryFn: ({ signal }) => getAccounts(signal),
    enabled: options.enabled ?? true,
  })
}
