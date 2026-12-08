import { useMutation, useQueryClient } from '@tanstack/react-query'

import { ApiError } from '../../api/client'
import { takeReview } from '../../api/tasks'

interface Variables {
  taskId: number
  version: string
}

/** A stale read that lost the race to take the review — worth a fresh fetch, same reasoning as `useReopenTaskMutation`'s `Conflict`/`NotFound`. */
const REFRESH_CODES = new Set(['Task.TakeReview.Conflict', 'Task.TakeReview.NotInReview', 'Task.TakeReview.AlreadyTaken'])

/**
 * `PUT /tasks/{id}/take-review` (f11 R1) — a deliberate button press, not a
 * drag, so this round-trips like `useReopenTaskMutation` rather than
 * optimistically updating like `useMoveTaskMutation`.
 */
export function useTakeReviewMutation(options: { onRefused: (code: string | null) => void }) {
  const queryClient = useQueryClient()

  return useMutation({
    mutationFn: ({ taskId, version }: Variables) => takeReview(taskId, version),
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
