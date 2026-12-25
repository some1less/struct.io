import { useCallback, useRef, useState } from 'react'
import { BuildForm } from '@/components/build-form'
import { BuildNotice } from '@/components/build-notice'
import { BuildProblem } from '@/components/build-problem'
import { BuildResult } from '@/components/build-result'
import { BuildSkeleton } from '@/components/build-skeleton'
import { PauseButton } from '@/components/pause-button'
import { budgetError, START_BUDGET } from '@/lib/budget'
import { changedInputs } from '@/lib/outdated'
import type { ComponentDto, GameOption, TaskOption } from '@/lib/types'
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
    (saved: ComponentDto[]) => void build({ budget: START_BUDGET, purpose: 'Gaming', pins: saved, games: [], tasks: [] }),
    [build],
  )
  const { pins, setPins, refresh, dropped, clearDropped } = useSavedPins(buildFirst)
  const [partsOpen, setPartsOpen] = useState(false)
  const [games, setGames] = useState<GameOption[]>([])
  const [gamesOpen, setGamesOpen] = useState(false)
  // The picks that lead the closed list. Taken when the list closes, so a row never moves under the pointer.
  const [gamesFirst, setGamesFirst] = useState<GameOption[]>([])
  const [tasks, setTasks] = useState<TaskOption[]>([])
  const [waveFrom, setWaveFrom] = useState<Point | null>(null)
  const [paused, setPaused] = useState(false)
  const budgetRef = useRef<HTMLInputElement>(null)
  const [answerRef, glideToAnswer] = useGlide(loading, built ?? failure)

  const changed = built && !loading ? changedInputs(toRequest(built.input), toRequest({ budget, purpose, pins, games, tasks })) : null

  function editBudget() {
    budgetRef.current?.focus()
    budgetRef.current?.select()
    // WebKit does not scroll to a field that is focused and then selected.
    budgetRef.current?.scrollIntoView({ block: 'center' })
  }

  function run() {
    // "Try again" is not disabled by the form, so the budget is checked here too.
    if (!budget || budgetError(budget, config?.minBudget ?? 0)) return editBudget()
    clearDropped()
    glideToAnswer()
    // The pressed button gets disabled or replaced, which would drop the focus to body.
    answerRef.current?.focus({ preventScroll: true })
    void build({ budget, purpose, pins, games, tasks }, refresh)
  }

  function openGames(open: boolean) {
    setGamesOpen(open)
    if (!open) setGamesFirst(games)
  }

  function openParts() {
    setPartsOpen(true)
    const calm = matchMedia('(prefers-reduced-motion: reduce)').matches
    const toggle = document.getElementById('my-parts')
    toggle?.focus({ preventScroll: true })
    toggle?.scrollIntoView({ block: 'center', behavior: calm ? 'auto' : 'smooth' })
  }

  // The wave starts at the centre of the chosen tile.
  function choosePurpose(next: PixelPurpose) {
    const tile = document.getElementById(`purpose-${next}`)!.getBoundingClientRect()
    setWaveFrom({ x: tile.x + tile.width / 2, y: tile.y + tile.height / 2 })
    setPurpose(next)
    if (next !== purpose) setGamesFirst(games)
  }

  function undo() {
    if (!built) return
    choosePurpose(built.input.purpose)
    setBudget(built.input.budget)
    setPins(built.input.pins)
    setGames(built.input.games)
    setGamesFirst(built.input.games)
    setTasks(built.input.tasks)
    budgetRef.current?.focus({ preventScroll: true })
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
            games={games}
            onGames={setGames}
            gamesFirst={gamesFirst}
            gamesOpen={gamesOpen}
            onGamesOpen={openGames}
            tasks={tasks}
            onTasks={setTasks}
            loading={loading}
            onBuild={run}
          />
          <BuildNotice changed={changed} dropped={dropped} onUndo={undo} />
        </div>

        <div ref={answerRef} tabIndex={-1} className="outline-none">
          {built && config ? (
            <BuildResult
              result={built.result}
              purpose={built.input.purpose}
              config={config}
              onChangeBudget={editBudget}
              onOpenParts={openParts}
            />
          ) : loading ? (
            <BuildSkeleton />
          ) : (
            failure && <BuildProblem {...failure} onRetry={run} onOpenParts={openParts} onChangeBudget={editBudget} />
          )}
        </div>

        <footer className="mt-6 text-center text-xs text-muted">
          Prices from x-kom, 26 Nov 2026. Performance from PassMark.
        </footer>
      </main>
    </div>
  )
}
