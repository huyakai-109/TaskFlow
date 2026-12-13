import { useHasPermission } from './useHasPermission'

/**
 * An account administrator: the only session that holds `ManageUsers` (f12
 * R2). The Admin has no project UI at all, so this decides between the
 * Accounts-only shell and the project shell. Read from the token's claim set,
 * never a role string; every server route re-checks.
 */
export function useIsAdmin(): boolean {
  return useHasPermission('ManageUsers')
}
