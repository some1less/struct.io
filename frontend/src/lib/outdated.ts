import type { RecommendationRequest } from './types'

const ids = (r: RecommendationRequest) => [...r.pinnedComponentIds].sort((a, b) => a - b).join(',')
const games = (r: RecommendationRequest) => [...r.games].sort((a, b) => a.localeCompare(b)).join(',')

// What differs between the inputs on screen and the request that produced the shown build.
export function changedInputs(built: RecommendationRequest, now: RecommendationRequest): string | null {
  const changed = [
    built.budget !== now.budget && 'budget',
    built.purpose !== now.purpose && 'purpose',
    // A switch of purpose empties or refills the list by itself.
    built.purpose === now.purpose && games(built) !== games(now) && 'games',
    ids(built) !== ids(now) && 'parts',
  ].filter((c) => c !== false)
  if (changed.length === 0) return null
  const last = changed.pop()!
  const names = changed.length ? `${changed.join(', ')} and ${last}` : last
  return `${names[0].toUpperCase()}${names.slice(1)} changed.`
}
