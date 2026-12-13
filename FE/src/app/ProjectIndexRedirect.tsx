import { Navigate, useParams } from 'react-router-dom'

/** `/projects/:projectId` → its board. */
export function ProjectIndexRedirect() {
  const { projectId } = useParams<{ projectId: string }>()
  return <Navigate to={`/projects/${projectId}/board`} replace />
}
