import type { AppConfig, ComponentDto, Purpose, RecommendationRequest, RecommendationResult } from './types'

// The dockerized API serves on :8080 (compose.yaml); override with VITE_API_BASE (e.g. :5165 for `dotnet run`).
const API_BASE = import.meta.env.VITE_API_BASE ?? 'http://localhost:8080'

export const PURPOSE_LABEL: Record<Purpose, string> = {
  Gaming: 'Gaming',
  Work: 'Work',
  Office: 'Office',
}

export const PURPOSE_DEFAULT_BUDGET: Record<Purpose, number> = {
  Gaming: 9000,
  Work: 12000,
  Office: 3500,
}

// The engine refused the request and said why; anything else is a server or network failure.
export class RequestRejected extends Error {}

export async function getConfig(): Promise<AppConfig> {
  const res = await fetch(`${API_BASE}/api/config`)
  if (!res.ok) throw new Error(`Could not load engine config (${res.status})`)
  return (await res.json()) as AppConfig
}

export async function getRecommendation(
  req: RecommendationRequest,
): Promise<RecommendationResult> {
  const res = await fetch(`${API_BASE}/api/algorithms/recommend`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(req),
  })
  // 422 carries a partial build (failedSlots), not an error
  if (!res.ok && res.status !== 422) {
    const body = await res.json().catch(() => ({}))
    if (res.status < 500 && body?.message) throw new RequestRejected(body.message)
    throw new Error(body?.message ?? `Request failed (${res.status})`)
  }
  return (await res.json()) as RecommendationResult
}

// null when the part is gone, e.g. after a catalog reseed; a hand-edited id like 1.5 gets 400, not 404.
export async function getComponent(id: number): Promise<ComponentDto | null> {
  const res = await fetch(`${API_BASE}/api/components/${id}`)
  if (res.status >= 400 && res.status < 500) return null
  if (!res.ok) throw new Error(`Could not load part ${id} (${res.status})`)
  return (await res.json()) as ComponentDto
}

// The API caps pageSize at 100; the catalog is small enough to load whole for client-side search.
export async function getAllComponents(): Promise<ComponentDto[]> {
  const all: ComponentDto[] = []
  for (let page = 1; ; page++) {
    const res = await fetch(`${API_BASE}/api/components?page=${page}&pageSize=100`)
    if (!res.ok) throw new Error(`Could not load parts (${res.status})`)
    const batch = (await res.json()) as ComponentDto[]
    all.push(...batch)
    if (batch.length < 100) return all
  }
}
