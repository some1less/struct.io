import { describe, expect, it } from 'vitest'
import { toRequest, type BuildInput } from './use-build'

const input: BuildInput = {
  budget: 5000,
  purpose: 'Gaming',
  pins: [],
  games: [
    { id: 'fits', name: 'Fits', minBudget: 5000 },
    { id: 'far', name: 'Far', minBudget: 5001 },
  ],
}

describe('toRequest', () => {
  it('leaves out the games above the budget', () => {
    expect(toRequest(input).games).toEqual(['fits'])
  })

  it('sends no games for Work', () => {
    expect(toRequest({ ...input, purpose: 'Work' }).games).toEqual([])
  })
})
