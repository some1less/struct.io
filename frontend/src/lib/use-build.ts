import { useCallback, useRef, useState } from 'react'
import { getConfig, getRecommendation, RequestRejected } from './api'
import type { AppConfig, RecommendationRequest, RecommendationResult } from './types'

export interface BuildFailure {
  kind: 'server' | 'rejected'
  message: string
}

interface Outcome {
  built: { request: RecommendationRequest; result: RecommendationResult } | null
  failure: BuildFailure | null
}

export function useBuild() {
  const [config, setConfig] = useState<AppConfig | null>(null)
  const [outcome, setOutcome] = useState<Outcome>({ built: null, failure: null })
  // True from the start: the first build follows the page load.
  const [loading, setLoading] = useState(true)
  const latest = useRef(0)
  const configRequest = useRef<Promise<AppConfig> | null>(null)

  const build = useCallback((request: RecommendationRequest): Promise<void> => {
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
      .then((loaded) => {
        setConfig(loaded)
        return getRecommendation(request)
      })
      .then(
        (result) => settle({ built: { request, result }, failure: null }),
        (e: unknown) =>
          settle({
            built: null,
            failure: {
              kind: e instanceof RequestRejected ? 'rejected' : 'server',
              message: e instanceof Error ? e.message : 'Something went wrong.',
            },
          }),
      )
  }, [])

  return { config, ...outcome, loading, build }
}
