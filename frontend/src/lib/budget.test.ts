import { describe, expect, it } from 'vitest'
import { budgetError, MAX_BUDGET } from './budget'
import { formatPln } from './format'

describe('budgetError', () => {
  it('accepts both limits', () => {
    expect(budgetError(2400, 2400)).toBe('')
    expect(budgetError(MAX_BUDGET, 2400)).toBe('')
  })

  it('names the limit that is broken', () => {
    expect(budgetError(2399, 2400)).toBe(`Minimum is ${formatPln(2400)}`)
    expect(budgetError(MAX_BUDGET + 1, 2400)).toBe(`Maximum is ${formatPln(MAX_BUDGET)}`)
  })
})
