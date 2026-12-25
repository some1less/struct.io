import { afterEach, describe, expect, it, vi } from 'vitest'
import { getAllComponents, getComponent, getRecommendation, RequestRejected } from './api'
import type { RecommendationResult } from './types'

const partial: RecommendationResult = {
  purpose: 'Gaming',
  totalBudget: 3000,
  actualTotalPrice: 2400,
  isSuccess: false,
  message: 'Partial build',
  slots: [],
  failedSlots: [{ category: 'Case', reason: 'No compatible case within budget', blockedByIds: [] }],
  power: null,
  games: [],
  unmetGames: [],
  tasks: [],
  unmetTasks: [],
}

function respond(status: number, body: unknown) {
  vi.stubGlobal('fetch', vi.fn().mockResolvedValue(new Response(JSON.stringify(body), { status })))
}

afterEach(() => vi.unstubAllGlobals())

describe('getRecommendation', () => {
  it('returns the partial build on 422', async () => {
    respond(422, partial)
    await expect(getRecommendation({ budget: 3000, purpose: 'Gaming', pinnedComponentIds: [], games: [], tasks: [] })).resolves.toEqual(partial)
  })

  it('throws the API message on other errors', async () => {
    respond(400, { message: 'Budget is too low.' })
    await expect(getRecommendation({ budget: 100, purpose: 'Gaming', pinnedComponentIds: [], games: [], tasks: [] })).rejects.toThrow(
      'Budget is too low.',
    )
  })
})

describe('getRecommendation errors', () => {
  const ask = () => getRecommendation({ budget: 3000, purpose: 'Gaming', pinnedComponentIds: [], games: [], tasks: [] }).catch((e: unknown) => e)

  it('rejects the request for a 4xx with a message', async () => {
    respond(400, { message: 'These parts do not fit.' })
    const error = await ask()
    expect(error).toBeInstanceOf(RequestRejected)
    expect((error as Error).message).toBe('These parts do not fit.')
  })

  it.each([
    [500, { message: 'Boom' }],
    [400, { title: 'Bad Request' }],
  ])('stays a plain error for %s %o', async (status, body) => {
    respond(status, body)
    const error = await ask()
    expect(error).toBeInstanceOf(Error)
    expect(error).not.toBeInstanceOf(RequestRejected)
  })
})

describe('getAllComponents', () => {
  it('pages until a short page', async () => {
    const full = Array.from({ length: 100 }, (_, id) => ({ id }))
    const fetchMock = vi
      .fn()
      .mockResolvedValueOnce(new Response(JSON.stringify(full)))
      .mockResolvedValueOnce(new Response(JSON.stringify([{ id: 100 }])))
    vi.stubGlobal('fetch', fetchMock)
    await expect(getAllComponents()).resolves.toHaveLength(101)
    expect(fetchMock).toHaveBeenCalledTimes(2)
  })
})

describe('getComponent', () => {
  it('treats any 4xx as a part that is gone', async () => {
    respond(400, {})
    await expect(getComponent(99999999999)).resolves.toBeNull()
    respond(404, {})
    await expect(getComponent(5)).resolves.toBeNull()
  })

  it('throws on a server error, so saved pins are kept', async () => {
    respond(500, {})
    await expect(getComponent(5)).rejects.toThrow()
  })
})
