import type { RecommendationRequest } from './types'

// True when the inputs on screen differ from the request that produced the shown build.
export function inputsChanged(built: RecommendationRequest | null, now: RecommendationRequest): boolean {
  if (!built) return false
  const ids = (r: RecommendationRequest) => [...r.pinnedComponentIds].sort((a, b) => a - b).join(',')
  return built.purpose !== now.purpose || built.budget !== now.budget || ids(built) !== ids(now)
}
