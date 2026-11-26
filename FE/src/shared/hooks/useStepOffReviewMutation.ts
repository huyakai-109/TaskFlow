import { useMutation, useQueryClient } from '@tanstack/react-query'

import { ApiError } from '../../api/client'
import { stepOffReview } from '../../api/tasks'

interface Variables {
  taskId: number
  version: string
  /** Optional for the current reviewer stepping off their own unfinished review; required (checked server-side) for `AssignAnyone` stepping someone else's off, finished or not (f11 R3, A1). */
  reason?: string
}

const REFRESH_CODES = new Set(['Task.StepOffReview.Conflict', 'Task.StepOffReview.NotInReview', 'Task.StepOffReview.NoReviewer'])

/**
 * `PUT /tasks/{id}/step-off-review` (f11 R3, A1 — renamed from
 * `useReleaseReviewMutation`/`release-review`). `ReasonRequired` is a field
 * error (the caller keeps the dialog open and shows it under the reason
 * field); `AlreadyFinished` (the reviewer's own step-off after they
 * finished) and every other refusal are reported through `onRefused`'s
 * `message` for a toast — same split `useAssignTaskMutation` makes between
 * its picker's inline error and everything else.
 */
export function useStepOffReviewMutation(options: { onRefused: (code: string | null, message: string | null) => void }) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: ({ taskId, version, reason }: Variables) => stepOffReview(taskId, version, reason),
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
