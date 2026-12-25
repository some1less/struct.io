import { describe, expect, it } from 'vitest'
import { readBottleneck } from './bottleneck'
import { buildRows } from './build'
import { stripFor } from './strip'
import type { RecommendationResult } from './types'
import { ALL_CATEGORIES, result, slot } from './test-fixtures'

function strip(r: RecommendationResult) {
  const { tone, items } = stripFor(r, buildRows(r), readBottleneck(r, 0.15, ['Gaming']))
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

  it('counts the picked games', () => {
    expect(strip(result(full(), { games: ['a'] })).texts).toContain('1 game picked')
    expect(strip(result(full(), { games: ['a', 'b'] })).texts).toContain('2 games picked')
  })

  it('warns about unmet games, but a partial build wins', () => {
    const s = strip(result(full(), { games: ['a', 'b'], unmetGames: ['a'] }))
    expect(s.tone).toBe('warn')
    expect(s.warned).toEqual(['Below the minimum of 1 game'])

    const slots = full().filter((x) => x.category !== 'Case')
    const partial = strip(result(slots, { games: ['a'], unmetGames: ['a'] }))
    expect(partial.tone).toBe('bad')
    expect(partial.warned).toEqual(['Not complete: 7 of 8 parts'])
  })

  it('warns about unmet tasks, but a partial build says only that it is incomplete', () => {
    const work = { purpose: 'Work', tasks: ['a', 'b'], unmetTasks: ['a'] }
    expect(strip(result(full(), work))).toEqual({
      tone: 'warn',
      texts: ['Work build', 'Complete: all 8 parts fit', 'Below the minimum of 1 task'],
      warned: ['Below the minimum of 1 task'],
    })
    expect(strip(result(full(), { ...work, unmetTasks: ['a', 'b'] })).warned).toEqual(['Below the minimum of 2 tasks'])

    const slots = full().filter((x) => x.category !== 'Case')
    expect(strip(result(slots, work)).warned).toEqual(['Not complete: 7 of 8 parts'])
  })

  it.each([
    [{ Cpu: 0.4 }, 'Stronger graphics card'],
    [{ Gpu: 0.4 }, 'Stronger processor'],
  ])('does not warn about a gap made for the games: %o', (scores, text) => {
    const s = strip(result(full(scores), { games: ['a'] }))
    expect(s.tone).toBe('good')
    expect(s.texts).toContain(text)
    expect(s.texts).not.toContain('Balanced')
  })

  it('still warns about a gap with a pinned card', () => {
    const slots = full({ Cpu: 0.4 }).map((x) => (x.category === 'Gpu' ? { ...x, isPinned: true } : x))
    expect(strip(result(slots, { games: ['a'] })).warned).toEqual(['Not balanced: weak processor'])
  })

  it('has no balance item for Work', () => {
    expect(strip(result(full({ Cpu: 0.4 }), { purpose: 'Work' }))).toEqual({
      tone: 'good',
      texts: ['Work build', 'Complete: all 8 parts fit'],
      warned: [],
    })
  })
})
