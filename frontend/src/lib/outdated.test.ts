import { describe, expect, it } from 'vitest'
import { changedInputs } from './outdated'
import type { RecommendationRequest } from './types'

const req = (over: Partial<RecommendationRequest> = {}): RecommendationRequest => ({
  budget: 9000,
  purpose: 'Gaming',
  pinnedComponentIds: [1, 2],
  ...over,
})

describe('changedInputs', () => {
  it('is null for the same inputs, whatever the pin order', () => {
    expect(changedInputs(req(), req({ pinnedComponentIds: [2, 1] }))).toBeNull()
  })

  it.each([
    [{ budget: 9100 }, 'Budget changed.'],
    [{ purpose: 'Work' as const }, 'Purpose changed.'],
    [{ pinnedComponentIds: [1] }, 'Parts changed.'],
    [{ budget: 9100, pinnedComponentIds: [] }, 'Budget and parts changed.'],
    [{ budget: 9100, purpose: 'Work' as const, pinnedComponentIds: [] }, 'Budget, purpose and parts changed.'],
  ])('names what changed: %o', (change, text) => {
    expect(changedInputs(req(), req(change))).toBe(text)
  })
})
