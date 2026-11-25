import { useMutation, useQueryClient } from '@tanstack/react-query'

import { ApiError } from '../../api/client'
import { releaseReview } from '../../api/tasks'

interface Variables {
  taskId: number
  version: string
  /** Optional for the current reviewer releasing their own review; required (checked server-side) for `AssignAnyone` releasing someone else's (f11 R3). */
  reason?: string
}

const REFRESH_CODES = new Set(['Task.ReleaseReview.Conflict', 'Task.ReleaseReview.NotInReview', 'Task.ReleaseReview.NoReviewer'])

/**
 * `PUT /tasks/{id}/release-review` (f11 R3). `ReasonRequired` is a field
 * error (the caller keeps the dialog open and shows it under the reason
 * field), every other refusal is reported through `onRefused`'s `message`
 * for a toast — same split `useAssignTaskMutation` makes between its
 * picker's inline error and everything else.
 */
export function useReleaseReviewMutation(options: { onRefused: (code: string | null, message: string | null) => void }) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: ({ taskId, version, reason }: Variables) => releaseReview(taskId, version, reason),
    onSuccess: (_task, variables) => {
      void queryClient.invalidateQueries({ queryKey: ['task', variables.taskId] })
      void queryClient.invalidateQueries({ queryKey: ['task', variables.taskId, 'history'] })
      void queryClient.invalidateQueries({ queryKey: ['board'] })
    },
    onError: (error, variables) => {
      const code = error instanceof ApiError ? error.errorCode : null
      const message = error instanceof ApiError ? error.message : null
      options.onRefused(code, message)

      if (code !== null && REFRESH_CODES.has(code)) {
        void queryClient.invalidateQueries({ queryKey: ['task', variables.taskId] })
        void queryClient.invalidateQueries({ queryKey: ['board'] })
      }
    },
  })
}
