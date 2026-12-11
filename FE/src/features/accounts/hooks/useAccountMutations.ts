import { useMutation, useQueryClient } from '@tanstack/react-query'

import { activateUser, changeUserRole, createUser, deactivateUser, resetUserPassword, unlockUser } from '../../../api/users'
import type { AccountRole } from '../../../api/types'

import { ACCOUNTS_QUERY_KEY } from './useAccountsQuery'

/** Every mutation here invalidates `['accounts']` (the Admin list, f12) and `['users']` (the task-side roster: pickers, avatar lookups) on success. */
function useInvalidateUsers() {
  const queryClient = useQueryClient()
  return () => {
    void queryClient.invalidateQueries({ queryKey: ACCOUNTS_QUERY_KEY })
    void queryClient.invalidateQueries({ queryKey: ['users'] })
  }
}

export function useCreateUserMutation() {
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: createUser,
    onSuccess: invalidate,
  })
}

export function useChangeUserRoleMutation() {
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: ({ id, role }: { id: number; role: AccountRole }) => changeUserRole(id, role),
    onSuccess: invalidate,
  })
}

export function useDeactivateUserMutation() {
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: (id: number) => deactivateUser(id),
    onSuccess: invalidate,
  })
}

export function useActivateUserMutation() {
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: (id: number) => activateUser(id),
    onSuccess: invalidate,
  })
}

/** Returns the one-time temporary password to the caller (shown once in a dialog); never cached, never logged. */
export function useResetUserPasswordMutation() {
  return useMutation({
    mutationFn: (id: number) => resetUserPassword(id),
  })
}

/** `PUT /users/{id}/unlock` (f12 G2). Also refetches the list on a failure: a Conflict/NotFound means the row on screen is stale. */
export function useUnlockUserMutation() {
  const queryClient = useQueryClient()
  const invalidate = useInvalidateUsers()
  return useMutation({
    mutationFn: (id: number) => unlockUser(id),
    onSuccess: invalidate,
    onError: () => void queryClient.invalidateQueries({ queryKey: ACCOUNTS_QUERY_KEY }),
  })
}
