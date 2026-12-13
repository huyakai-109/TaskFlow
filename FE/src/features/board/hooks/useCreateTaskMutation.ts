import { useMutation, useQueryClient } from '@tanstack/react-query'

import type { CreateTaskInput } from '../../../api/tasks'
import { createTask } from '../../../api/tasks'
import { useRequiredProjectId } from '../../../shared/hooks/useCurrentProject'

/**
 * `POST projects/{projectId}/tasks` (the project the screen is in). No optimistic update: there is no existing board card to
 * update against, and the new card's id/`version` only exist once the server
 * answers, so a plain pending/error/success flow is the right fit here.
 */
export function useCreateTaskMutation() {
  const queryClient = useQueryClient()
  const projectId = useRequiredProjectId()

  return useMutation({
    mutationFn: (input: CreateTaskInput) => createTask(projectId, input),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['board'] })
    },
  })
}
