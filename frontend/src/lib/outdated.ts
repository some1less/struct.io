import type { RecommendationRequest } from './types'

const ids = (r: RecommendationRequest) => [...r.pinnedComponentIds].sort((a, b) => a - b).join(',')
const list = (picked: string[]) => [...picked].sort((a, b) => a.localeCompare(b)).join(',')

// What differs between the inputs on screen and the request that produced the shown build.
export function changedInputs(built: RecommendationRequest, now: RecommendationRequest): string | null {
  const changed = [
    built.budget !== now.budget && 'budget',
    built.purpose !== now.purpose && 'purpose',
    // A switch of purpose empties or refills the lists by itself.
    built.purpose === now.purpose && list(built.games) !== list(now.games) && 'games',
    built.purpose === now.purpose && list(built.tasks) !== list(now.tasks) && 'tasks',
    ids(built) !== ids(now) && 'parts',
  ].filter((c) => c !== false)
  if (changed.length === 0) return null
  const last = changed.pop()!
  const names = changed.length ? `${changed.join(', ')} and ${last}` : last
  return `${names[0].toUpperCase()}${names.slice(1)} changed.`
}
