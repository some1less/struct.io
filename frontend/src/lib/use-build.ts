import { useCallback, useRef, useState } from 'react'
import { getConfig, getRecommendation, RequestRejected } from './api'
import { pinsTotal } from './pins'
import type { AppConfig, ComponentDto, Purpose, RecommendationRequest, RecommendationResult } from './types'

export interface BuildInput {
  budget: number
  purpose: Purpose
  pins: ComponentDto[]
}

export const toRequest = ({ budget, purpose, pins }: BuildInput): RecommendationRequest => ({
  budget,
  purpose,
  pinnedComponentIds: pins.map((c) => c.id),
})

export interface BuildFailure {
  kind: 'server' | 'rejected'
  message: string
  /** The parts that were sent cost more than the budget that was sent. */
  overBudget: boolean
}

interface Outcome {
  built: { request: RecommendationRequest; pins: ComponentDto[]; result: RecommendationResult } | null
  failure: BuildFailure | null
}

export function useBuild() {
  const [config, setConfig] = useState<AppConfig | null>(null)
  const [outcome, setOutcome] = useState<Outcome>({ built: null, failure: null })
  // True from the start: the first build follows the page load.
  const [loading, setLoading] = useState(true)
  const latest = useRef(0)
  const configRequest = useRef<Promise<AppConfig> | null>(null)

  const build = useCallback((input: BuildInput): Promise<void> => {
    const id = ++latest.current
    const request = toRequest(input)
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
      .then((loaded) => {
        setConfig(loaded)
        return getRecommendation(request)
      })
      .then(
        (result) => settle({ built: { request, pins: input.pins, result }, failure: null }),
        (e: unknown) =>
          settle({
            built: null,
            failure: {
              kind: e instanceof RequestRejected ? 'rejected' : 'server',
              message: e instanceof Error ? e.message : 'Something went wrong.',
              overBudget: pinsTotal(input.pins) > input.budget,
            },
          }),
      )
  }, [])

  return { config, ...outcome, loading, build }
}
