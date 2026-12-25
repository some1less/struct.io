import { useCallback, useRef, useState } from 'react'
import { getConfig, getRecommendation, RequestRejected } from './api'
import { fits } from './games'
import { pinsTotal } from './pins'
import type {
  AppConfig,
  ComponentDto,
  GameOption,
  Purpose,
  RecommendationRequest,
  RecommendationResult,
  TaskOption,
} from './types'

export interface BuildInput {
  budget: number
  purpose: Purpose
  pins: ComponentDto[]
  games: GameOption[]
  tasks: TaskOption[]
}

const within = (picked: GameOption[], budget: number) => picked.filter((p) => fits(p, budget)).map((p) => p.id)

export const toRequest = ({ budget, purpose, pins, games, tasks }: BuildInput): RecommendationRequest => ({
  budget,
  purpose,
  pinnedComponentIds: pins.map((c) => c.id),
  games: purpose === 'Gaming' ? within(games, budget) : [],
  tasks: purpose === 'Work' ? within(tasks, budget) : [],
})

export interface BuildFailure {
  kind: 'server' | 'rejected'
  message: string
  /** The parts that were sent cost more than the budget that was sent. */
  overBudget: boolean
  hasParts: boolean
}

interface Outcome {
  built: { input: BuildInput; result: RecommendationResult } | null
  failure: BuildFailure | null
}

type RefreshPins = (pins: ComponentDto[]) => Promise<ComponentDto[]>

export function useBuild() {
  const [config, setConfig] = useState<AppConfig | null>(null)
  const [outcome, setOutcome] = useState<Outcome>({ built: null, failure: null })
  // True from the start: the first build follows the page load.
  const [loading, setLoading] = useState(true)
  const latest = useRef(0)
  const configRequest = useRef<Promise<AppConfig> | null>(null)

  // `refresh` re-reads the pins inside the build, so loading is already on and a later build still wins.
  const build = useCallback((input: BuildInput, refresh?: RefreshPins): Promise<void> => {
    const id = ++latest.current
    setLoading(true)
    // A failed config request is forgotten, so the next build asks again.
    configRequest.current ??= getConfig().catch((e: unknown) => {
      configRequest.current = null
      throw e
    })
    const settle = (next: Outcome) => {
      if (id !== latest.current) return
      setOutcome(next)
      setLoading(false)
    }
    return configRequest.current
      .then(async (loaded) => {
        setConfig(loaded)
        if (refresh) input = { ...input, pins: await refresh(input.pins) }
        return getRecommendation(toRequest(input))
      })
      .then(
        (result) => settle({ built: { input, result }, failure: null }),
        (e: unknown) =>
          settle({
            built: null,
            failure: {
              kind: e instanceof RequestRejected ? 'rejected' : 'server',
              message: e instanceof Error ? e.message : 'Something went wrong.',
              overBudget: pinsTotal(input.pins) > input.budget,
              hasParts: input.pins.length > 0,
            },
          }),
      )
  }, [])

  return { config, ...outcome, loading, build }
}
