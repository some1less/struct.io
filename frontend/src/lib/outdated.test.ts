import { describe, expect, it } from 'vitest'
import { changedInputs } from './outdated'
import type { RecommendationRequest } from './types'

const req = (over: Partial<RecommendationRequest> = {}): RecommendationRequest => ({
  budget: 9000,
  purpose: 'Gaming',
  pinnedComponentIds: [1, 2],
  games: [],
  tasks: [],
  ...over,
})

describe('changedInputs', () => {
  it('is null for the same inputs, whatever the pin order', () => {
    expect(changedInputs(req(), req({ pinnedComponentIds: [2, 1] }))).toBeNull()
  })

  it('names the games, whatever their order', () => {
    expect(changedInputs(req({ games: ['a', 'b'] }), req({ games: ['b', 'a'] }))).toBeNull()
    expect(changedInputs(req(), req({ games: ['a'] }))).toBe('Games changed.')
    expect(changedInputs(req(), req({ games: ['a'], budget: 9100, pinnedComponentIds: [] }))).toBe('Budget, games and parts changed.')
  })

  it('does not name the games on a change of purpose', () => {
    expect(changedInputs(req({ games: ['a'] }), req({ purpose: 'Work' }))).toBe('Purpose changed.')
  })

  it('names the tasks the way it names the games', () => {
    const work = (tasks: string[], budget = 9000) => req({ purpose: 'Work', tasks, budget })
    expect(changedInputs(work(['a', 'b']), work(['b', 'a']))).toBeNull()
    expect(changedInputs(work([]), work(['a']))).toBe('Tasks changed.')
    expect(changedInputs(work([]), work(['a'], 9100))).toBe('Budget and tasks changed.')
    expect(changedInputs(work(['a']), req())).toBe('Purpose changed.')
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
