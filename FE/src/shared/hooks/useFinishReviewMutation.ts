import { useMutation, useQueryClient } from '@tanstack/react-query'

import { ApiError } from '../../api/client'
import { finishReview } from '../../api/tasks'

interface Variables {
  taskId: number
  version: string
}

/** A stale read that lost the race to finish — worth a fresh fetch, same reasoning as `useTakeReviewMutation`'s refresh codes. */
const REFRESH_CODES = new Set(['Task.FinishReview.Conflict', 'Task.FinishReview.NotInReview', 'Task.FinishReview.AlreadyFinished'])

/**
 * `PUT /tasks/{id}/finish-review` (f11 R1a, A1) — same invalidation shape as
 * `useMoveTaskMutation`/`useTakeReviewMutation`: the task's own cache, its
 * history and the `['board']` family (which also refreshes the review queue,
 * f11 R16). The `ReviewCompleted` notification is written server-side only;
 * no separate invalidation is needed for it here.
 */
export function useFinishReviewMutation(options: { onRefused: (code: string | null) => void }) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: ({ taskId, version }: Variables) => finishReview(taskId, version),
    onSuccess: (_task, variables) => {
      void queryClient.invalidateQueries({ queryKey: ['task', variables.taskId] })
      void queryClient.invalidateQueries({ queryKey: ['task', variables.taskId, 'history'] })
      void queryClient.invalidateQueries({ queryKey: ['board'] })
    },
    onError: (error, variables) => {
      const code = error instanceof ApiError ? error.errorCode : null
      options.onRefused(code)

      if (code !== null && REFRESH_CODES.has(code)) {
        void queryClient.invalidateQueries({ queryKey: ['task', variables.taskId] })
        void queryClient.invalidateQueries({ queryKey: ['board'] })
      }
    },
  })
}
