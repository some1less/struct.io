import { useCallback, useRef, useState } from 'react'
import { BuildForm } from '@/components/build-form'
import { BuildNotice } from '@/components/build-notice'
import { BuildProblem } from '@/components/build-problem'
import { BuildResult } from '@/components/build-result'
import { BuildSkeleton } from '@/components/build-skeleton'
import { PauseButton } from '@/components/pause-button'
import { budgetError, START_BUDGET } from '@/lib/budget'
import { changedInputs } from '@/lib/outdated'
import type { ComponentDto } from '@/lib/types'
import { toRequest, useBuild } from '@/lib/use-build'
import { useGlide } from '@/lib/use-glide'
import { useSavedPins } from '@/lib/use-saved-pins'
import { purposeStyle, type PixelPurpose } from '@/pixel/palette'
import { PixelBackground } from '@/pixel/pixel-background'
import { PixelHeadline } from '@/pixel/pixel-headline'
import type { Point } from '@/pixel/wave'

export default function App() {
  const { config, built, failure, loading, build } = useBuild()
  const [purpose, setPurpose] = useState<PixelPurpose>('Gaming')
  const [budget, setBudget] = useState(START_BUDGET)
  const buildFirst = useCallback(
    (saved: ComponentDto[]) => void build({ budget: START_BUDGET, purpose: 'Gaming', pins: saved }),
    [build],
  )
  const { pins, setPins, dropped, clearDropped } = useSavedPins(buildFirst)
  const [partsOpen, setPartsOpen] = useState(false)
  const [waveFrom, setWaveFrom] = useState<Point | null>(null)
  const [paused, setPaused] = useState(false)
  const budgetRef = useRef<HTMLInputElement>(null)
  const [answerRef, glideToAnswer] = useGlide(loading, built ?? failure)

  const changed = built && !loading ? changedInputs(built.request, toRequest({ budget, purpose, pins })) : null

  function editBudget() {
    budgetRef.current?.focus()
    budgetRef.current?.select()
  }

  function run() {
    // "Try again" is not disabled by the form, so the budget is checked here too.
    if (!budget || budgetError(budget, config?.minBudget ?? 0)) return editBudget()
    clearDropped()
    glideToAnswer()
    // The pressed button gets disabled or replaced, which would drop the focus to body.
    answerRef.current?.focus({ preventScroll: true })
    void build({ budget, purpose, pins })
  }

  function openParts() {
    setPartsOpen(true)
    const calm = matchMedia('(prefers-reduced-motion: reduce)').matches
    const toggle = document.getElementById('my-parts')
    toggle?.focus({ preventScroll: true })
    toggle?.scrollIntoView({ block: 'center', behavior: calm ? 'auto' : 'smooth' })
  }

  function choosePurpose(next: PixelPurpose, from: Point) {
    setWaveFrom(from)
    setPurpose(next)
  }

  function undo() {
    if (!built) return
    const previous = built.request.purpose as PixelPurpose
    const tile = document.getElementById(`purpose-${previous}`)!.getBoundingClientRect()
    choosePurpose(previous, { x: tile.x + tile.width / 2, y: tile.y + tile.height / 2 })
    setBudget(built.request.budget)
    setPins(built.pins)
    document.getElementById('build')?.focus({ preventScroll: true })
  }

  return (
    <div className="min-h-dvh" style={purposeStyle(purpose)}>
      <PixelBackground purpose={purpose} waveFrom={waveFrom} paused={paused} />
      <PauseButton paused={paused} onChange={setPaused} />

      <main className="relative z-10 px-4 pt-16 pb-36 text-sm">
        <div className="mx-auto mb-10 w-fit">
          <PixelHeadline paused={paused} />
        </div>

        <div className="mx-auto w-[640px]">
          <BuildForm
            config={config}
            purpose={purpose}
            onPurpose={choosePurpose}
            budget={budget}
            onBudget={setBudget}
            budgetRef={budgetRef}
            pins={pins}
            onPins={setPins}
            partsOpen={partsOpen}
            onPartsOpen={setPartsOpen}
            loading={loading}
            onBuild={run}
          />
          <BuildNotice changed={changed} dropped={dropped} onUndo={undo} />
        </div>

        <div ref={answerRef} tabIndex={-1} className="outline-none">
          {built && config ? (
            <BuildResult
              result={built.result}
              purpose={built.request.purpose as PixelPurpose}
              config={config}
              onChangeBudget={editBudget}
            />
          ) : loading ? (
            <BuildSkeleton />
          ) : (
            failure && <BuildProblem {...failure} onRetry={run} onOpenParts={openParts} />
          )}
        </div>

        <footer className="mt-6 text-center text-xs text-muted">
          Prices from x-kom, 26 Nov 2026. Performance from PassMark.
        </footer>
      </main>
    </div>
  )
}
