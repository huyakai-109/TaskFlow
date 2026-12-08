import { useMutation, useQueryClient } from '@tanstack/react-query'

import { updateTimeEntry } from '../../../api/timeEntries'
import type { UpdateTimeEntryInput } from '../../../api/timeEntries'

import { invalidateTimeLog } from './invalidateTimeLog'

interface Variables extends UpdateTimeEntryInput {
  entryId: number
}

/** `PUT /tasks/{id}/time-entries/{entryId}`; a refused edit still refreshes so `version` and `canEdit` are current for the retry. */
export function useUpdateTimeEntryMutation(taskId: number) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: ({ entryId, ...input }: Variables) => updateTimeEntry(taskId, entryId, input),
    onSettled: () => invalidateTimeLog(queryClient, taskId),
  })
}
