import { useMutation, useQueryClient } from '@tanstack/react-query'

import { createTimeEntry } from '../../../api/timeEntries'
import type { CreateTimeEntryInput } from '../../../api/timeEntries'

import { invalidateTimeLog } from './invalidateTimeLog'

/**
 * `POST /tasks/{id}/time-entries`. Refreshes on failure too: a refusal such as
 * `NotHolder` or `Conflict` means the summary's `canLog*` flags are stale.
 * The dialog reads `error` and keeps the user's input.
 */
export function useCreateTimeEntryMutation(taskId: number) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: (input: CreateTimeEntryInput) => createTimeEntry(taskId, input),
    onSettled: () => invalidateTimeLog(queryClient, taskId),
  })
}
