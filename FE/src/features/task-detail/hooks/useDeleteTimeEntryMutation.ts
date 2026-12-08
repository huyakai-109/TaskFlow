import { useMutation, useQueryClient } from '@tanstack/react-query'

import { deleteTimeEntry } from '../../../api/timeEntries'

import { invalidateTimeLog } from './invalidateTimeLog'

interface Variables {
  entryId: number
  version: string
}

/** `DELETE /tasks/{id}/time-entries/{entryId}?version=`. */
export function useDeleteTimeEntryMutation(taskId: number) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: ({ entryId, version }: Variables) => deleteTimeEntry(taskId, entryId, version),
    onSettled: () => invalidateTimeLog(queryClient, taskId),
  })
}
