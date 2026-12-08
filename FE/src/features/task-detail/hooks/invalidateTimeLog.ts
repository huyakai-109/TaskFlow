import type { QueryClient } from '@tanstack/react-query'

/** Entries, totals and the Activity timeline all change with a time-entry write (f11 R12 writes a history row in the same commit). */
export function invalidateTimeLog(queryClient: QueryClient, taskId: number): void {
  void queryClient.invalidateQueries({ queryKey: ['task', taskId, 'time-entries'] })
  void queryClient.invalidateQueries({ queryKey: ['task', taskId, 'time-summary'] })
  void queryClient.invalidateQueries({ queryKey: ['task', taskId, 'history'] })
}
