import { describe, expect, it } from 'vitest'
import { byBudget, closedRows, togglePick } from './games'

const game = (id: string, minBudget = 3000) => ({ id, name: `Game ${id}`, minBudget })
const ids = (games: { id: string }[]) => games.map((g) => g.id)
// In order of popularity.
const ALL = ['f', 'b', 'e', 'a', 'd', 'c', 'g'].map((id) => game(id))

describe('closedRows', () => {
  it('gives the five most popular', () => {
    expect(ids(closedRows(ALL, []))).toEqual(['f', 'b', 'e', 'a', 'd'])
  })

  it('puts the picks first, both parts in popularity order', () => {
    expect(ids(closedRows(ALL, [game('g'), game('a')]))).toEqual(['a', 'g', 'f', 'b', 'e'])
  })

  it('works with fewer than five games', () => {
    expect(ids(closedRows(ALL.slice(0, 2), []))).toEqual(['f', 'b'])
  })
})

describe('byBudget', () => {
  it('sorts both groups by name; a game at exactly the budget is near', () => {
    const { near, far } = byBudget([game('d', 9000), game('c', 5000), game('b', 5001), game('a', 100)], 5000)
    expect(ids(near)).toEqual(['a', 'c'])
    expect(ids(far)).toEqual(['b', 'd'])
  })
})

describe('togglePick', () => {
  it('adds a game and takes it out again, by id', () => {
    const one = togglePick([], game('a'))
    expect(ids(one)).toEqual(['a'])
    expect(togglePick(one, game('a'))).toEqual([])
  })
})
