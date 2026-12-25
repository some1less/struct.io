import { describe, expect, it } from 'vitest'
import { toRequest, type BuildInput } from './use-build'

const task = (id: string, minBudget: number) => ({
  id,
  name: id,
  minBudget,
  needsGpu: false,
  minCpuCores: 0,
  minRamGb: 0,
  minGpuVramGb: 0,
})

const input: BuildInput = {
  budget: 5000,
  purpose: 'Gaming',
  pins: [],
  games: [
    { id: 'fits', name: 'Fits', minBudget: 5000 },
    { id: 'far', name: 'Far', minBudget: 5001 },
  ],
  tasks: [task('near', 5000), task('dear', 5001)],
}

describe('toRequest', () => {
  it('leaves out the games above the budget', () => {
    expect(toRequest(input).games).toEqual(['fits'])
  })

  it('sends no games for Work', () => {
    expect(toRequest({ ...input, purpose: 'Work' }).games).toEqual([])
  })

  it('sends tasks only for Work, and only those within the budget', () => {
    expect(toRequest({ ...input, purpose: 'Work' }).tasks).toEqual(['near'])
    expect(toRequest(input).tasks).toEqual([])
  })
})
