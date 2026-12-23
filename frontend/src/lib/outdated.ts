import type { RecommendationRequest } from './types'

// True when the inputs on screen differ from the request that produced the shown build.
export function inputsChanged(built: RecommendationRequest | null, now: RecommendationRequest): boolean {
  return built !== null && changedInputs(built, now) !== null
}

const ids = (r: RecommendationRequest) => [...r.pinnedComponentIds].sort((a, b) => a - b).join(',')

export function changedInputs(built: RecommendationRequest, now: RecommendationRequest): string | null {
  const changed = [
    built.budget !== now.budget && 'budget',
    built.purpose !== now.purpose && 'purpose',
    ids(built) !== ids(now) && 'parts',
  ].filter((c) => c !== false)
  if (changed.length === 0) return null
  const last = changed.pop()!
  const names = changed.length ? `${changed.join(', ')} and ${last}` : last
  return `${names[0].toUpperCase()}${names.slice(1)} changed.`
}
