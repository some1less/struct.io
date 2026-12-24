import { formatPln } from './format'

export const START_BUDGET = 9400
export const MAX_BUDGET = 25000

// Empty when the budget can be sent. 0 is an empty field; `min` is 0 while the config is unknown.
export function budgetError(budget: number, min: number): string {
  if (budget < min) return `Minimum is ${formatPln(min)}`
  return budget > MAX_BUDGET ? `Maximum is ${formatPln(MAX_BUDGET)}` : ''
}
