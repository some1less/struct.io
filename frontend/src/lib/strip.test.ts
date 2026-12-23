import { describe, expect, it } from 'vitest'
import { readBottleneck } from './bottleneck'
import { buildRows } from './build'
import { stripFor } from './strip'
import type { RecommendationResult } from './types'
import { ALL_CATEGORIES, result, slot } from './test-fixtures'

function strip(r: RecommendationResult) {
  const judges = r.purpose === 'Gaming'
  const { tone, items } = stripFor(r, buildRows(r), readBottleneck(r, 0.15, ['Gaming']), judges)
  return { tone, texts: items.map((i) => i.text), warned: items.filter((i) => i.warn).map((i) => i.text) }
}
const full = (scores: Record<string, number> = {}) => ALL_CATEGORIES.map((c) => slot(c, {}, { score: scores[c] ?? 0.8 }))

describe('stripFor', () => {
  it('good', () => {
    expect(strip(result(full()))).toEqual({ tone: 'good', texts: ['Gaming build', 'Complete: all 8 parts fit', 'Balanced'], warned: [] })
  })

  it.each([
    [{ Cpu: 0.4 }, 'Not balanced: weak processor'],
    [{ Gpu: 0.4 }, 'Not balanced: weak graphics card'],
  ])('warn for %o', (scores, text) => {
    const s = strip(result(full(scores)))
    expect(s.tone).toBe('warn')
    expect(s.warned).toEqual([text])
  })

  it('bad: a partial build wins over balance', () => {
    const slots = full({ Cpu: 0.4 }).filter((s) => s.category !== 'Case')
    expect(strip(result(slots))).toEqual({ tone: 'bad', texts: ['Gaming build', 'Not complete: 7 of 8 parts'], warned: ['Not complete: 7 of 8 parts'] })
  })

  it('unknown for a pinned processor without a PassMark score', () => {
    const slots = full().map((s) => (s.category === 'Cpu' ? slot('Cpu', {}, { isPinned: true, source: 'None', score: 0 }) : s))
    expect(strip(result(slots))).toEqual({
      tone: 'unknown',
      texts: ['Gaming build', 'Complete: all 8 parts fit', 'Balance unknown', '1 of your parts used'],
      warned: [],
    })
  })

  it('has no balance item for Work', () => {
    expect(strip(result(full({ Cpu: 0.4 }), { purpose: 'Work' }))).toEqual({
      tone: 'good',
      texts: ['Work build', 'Complete: all 8 parts fit'],
      warned: [],
    })
  })
})
