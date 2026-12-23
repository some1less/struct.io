import { useEffect, useRef, useState } from 'react'
import {
  AlertCircle,
  Box,
  CircuitBoard,
  Cpu,
  ExternalLink,
  Fan,
  HardDrive,
  MemoryStick,
  MonitorPlay,
  Power,
  type LucideIcon,
} from 'lucide-react'
import type { AppConfig, ComponentDto, Purpose, RecommendationRequest, RecommendationResult, SlotRecommendation } from '@/lib/types'
import { getComponent, PURPOSE_LABEL } from '@/lib/api'
import { balanceLabel, readBottleneck, STATUS_BLURB, type BottleneckStatus } from '@/lib/bottleneck'
import { explainSlot, type Reason } from '@/lib/explain'
import { categoryLabel, formatPln, productUrl, sortByCategory, specSheet, topPart } from '@/lib/format'
import { changedInputs } from '@/lib/outdated'
import { loadPins, refreshPins, savePins } from '@/lib/pins'
import { useBuild } from '@/lib/use-build'
import { BuildForm } from '@/components/build-form'
import { BuildNotice } from '@/components/build-notice'
import { Tip } from '@/components/ui/tip'
import { BalanceScale } from '@/components/ui/balance-scale'
import { cn } from '@/lib/utils'
import { purposeStyle, type PixelPurpose } from '@/pixel/palette'
import { PixelBackground } from '@/pixel/pixel-background'
import { PixelHeadline } from '@/pixel/pixel-headline'
import { PixelIcon } from '@/pixel/pixel-icon'
import type { Point } from '@/pixel/wave'

const START_BUDGET = 9400

const CATEGORY_ICON: Record<string, LucideIcon> = {
  Cpu,
  Gpu: MonitorPlay,
  Motherboard: CircuitBoard,
  Ram: MemoryStick,
  Ssd: HardDrive,
  Hdd: HardDrive,
  Psu: Power,
  Case: Box,
  Cooler: Fan,
}

export default function App() {
  const { config, built, failure, loading, build } = useBuild()
  const [purpose, setPurpose] = useState<PixelPurpose>('Gaming')
  const [budget, setBudget] = useState(START_BUDGET)
  const [savedPins] = useState(loadPins)
  const [pins, setPins] = useState<ComponentDto[]>(savedPins)
  const [sentPins, setSentPins] = useState<ComponentDto[]>([])
  const [droppedPins, setDroppedPins] = useState(0)
  const [partsOpen, setPartsOpen] = useState(false)
  const [waveFrom, setWaveFrom] = useState<Point | null>(null)
  const [paused, setPaused] = useState(false)
  const budgetRef = useRef<HTMLInputElement>(null)

  useEffect(() => savePins(pins), [pins])

  useEffect(() => {
    document.documentElement.classList.toggle('px-paused', paused)
  }, [paused])

  // Build once on first load, with the saved parts at today's prices.
  // If the API is down, saved parts are kept; the build reports the error.
  useEffect(() => {
    let cancelled = false
    void refreshPins(savedPins, getComponent)
      .catch(() => savedPins)
      .then((current) => {
        if (cancelled) return
        // Parts added or removed while this ran stay as the user left them.
        setPins((now) => now.flatMap((p) => (savedPins.includes(p) ? (current.find((c) => c.id === p.id) ?? []) : p)))
        setDroppedPins(savedPins.length - current.length)
        setSentPins(current)
        return build({ budget: START_BUDGET, purpose: 'Gaming', pinnedComponentIds: current.map((c) => c.id) })
      })
    return () => {
      cancelled = true
    }
  }, [build, savedPins])

  const request: RecommendationRequest = { budget, purpose, pinnedComponentIds: pins.map((c) => c.id) }
  const changed = built && !loading ? changedInputs(built.request, request) : null

  function run() {
    setDroppedPins(0)
    setSentPins(pins)
    void build(request)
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
    setPins(sentPins)
    document.getElementById('build')?.focus({ preventScroll: true })
  }

  return (
    <div className="min-h-dvh" style={purposeStyle(purpose)}>
      <PixelBackground purpose={purpose} waveFrom={waveFrom} paused={paused} />
      <button
        type="button"
        aria-pressed={paused}
        onClick={() => setPaused(!paused)}
        className="fixed top-5 right-5 z-20 flex cursor-pointer items-center gap-2 rounded-lg px-2.5 py-1.5 text-[13px] text-muted hover:bg-surface motion-reduce:hidden"
      >
        <PixelIcon name={paused ? 'play' : 'pause'} className="h-3 w-auto" />
        {paused ? 'Play motion' : 'Pause motion'}
      </button>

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
          <BuildNotice changed={changed} dropped={droppedPins} onUndo={undo} />

          {failure && (
            <div role="alert" className="flex items-center gap-2 rounded-xl border border-bad/30 bg-surface p-4 text-bad">
              <AlertCircle size={16} aria-hidden />
              {failure.message}
            </div>
          )}
          {built && config && <Result result={built.result} config={config} />}
          {!built && loading && <div className="card grid place-items-center p-12 text-faint">Building your PC…</div>}
        </div>

        <footer className="mt-6 text-center text-xs text-muted">
          Prices from x-kom, 26 Nov 2026. Performance from PassMark.
        </footer>
      </main>
    </div>
  )
}

function Result({ result, config }: { result: RecommendationResult; config: AppConfig }) {
  const slots = [...result.slots].sort((a, b) => sortByCategory(a.category) - sortByCategory(b.category))
  const spent = Math.min(100, (result.actualTotalPrice / result.totalBudget) * 100)
  const reading = readBottleneck(result, config.bottleneckThreshold, config.bottleneckPurposes)
  const purpose = PURPOSE_LABEL[result.purpose as Purpose] ?? result.purpose

  return (
    <section className="card">
      <div className="p-5 sm:p-6">
        <div className="flex flex-wrap items-center gap-2">
          <Tip
            className={result.isSuccess ? 'bg-good/10 text-good' : 'bg-bad/10 text-bad'}
            tip={
              result.isSuccess
                ? 'All parts were found and they work together.'
                : 'Some parts could not be found within this budget.'
            }
          >
            <span className={cn('h-1.5 w-1.5 rounded-full', result.isSuccess ? 'bg-good' : 'bg-bad')} />
            {result.isSuccess ? 'Complete build' : 'Partial build'}
          </Tip>
          <Tip
            className="text-muted"
            tip="The use you selected. It decides which parts get more of the budget."
          >
            For {purpose.toLowerCase()}
          </Tip>
          {reading && (
            <Tip
              className={BALANCE_CLASS[reading.status]}
              tip={
                <>
                  {STATUS_BLURB[reading.status]}
                  <BalanceScale reading={reading} threshold={config.bottleneckThreshold} />
                </>
              }
            >
              {balanceLabel(reading)}
            </Tip>
          )}
        </div>

        <div className="mt-5 flex items-baseline justify-between">
          <span className="text-3xl font-semibold tabular-nums text-fg">{formatPln(result.actualTotalPrice)}</span>
          <span className="text-sm text-muted tabular-nums">of {formatPln(result.totalBudget)}</span>
        </div>
        <div className="mt-3 h-1.5 overflow-hidden rounded-full bg-surface-2">
          <div className="h-full rounded-full bg-[var(--accent)]" style={{ width: `${spent}%` }} />
        </div>
      </div>

      <h2 className="border-t border-line px-5 pt-4 pb-2 text-xs font-medium tracking-wide text-faint uppercase sm:px-6">
        The build · {slots.length} parts
      </h2>
      <ul className="divide-y divide-line">
        {slots.map((slot) => (
          <PartRow key={slot.category} slot={slot} reason={explainSlot(slot, result, reading)} />
        ))}
      </ul>

      {result.failedSlots.length > 0 && (
        <div className="rounded-b-[1.25rem] border-t border-line bg-warn/5 px-5 py-4 text-sm sm:px-6">
          <p className="font-medium text-warn">Could not fill</p>
          <ul className="mt-1 space-y-1 text-muted">
            {result.failedSlots.map((f) => (
              <li key={f.category}>
                <span className="font-medium text-fg">{categoryLabel(f.category)}</span> — {f.reason}
              </li>
            ))}
          </ul>
        </div>
      )}
    </section>
  )
}

const BALANCE_CLASS: Record<BottleneckStatus, string> = {
  balanced: 'bg-good/10 text-good',
  'cpu-bound': 'bg-yellow-100 text-yellow-800',
  'gpu-bound': 'bg-yellow-100 text-yellow-800',
  unknown: 'text-muted',
}

function PartRow({ slot, reason }: { slot: SlotRecommendation; reason: Reason | null }) {
  const top = topPart(slot)
  if (!top) return null
  const Icon = CATEGORY_ICON[slot.category] ?? Box
  const part = top.component
  const specs = specSheet(slot.category, part.technicalSpecs)
    .slice(0, 3)
    // A bare number ("14") means nothing without its label; values with units or words read on their own.
    .map((s) => (/^[\d.,]+$/.test(s.value) ? `${s.label} ${s.value}` : s.value))
    .join(' · ')
  const url = productUrl(part.sourceUrl)
  const scoreLabel = `Performance score ${top.performanceScore.toFixed(2)} (within category)`

  return (
    <li className="flex items-center gap-4 px-5 py-3.5 sm:px-6">
      <span className="grid h-10 w-10 shrink-0 place-items-center rounded-xl bg-surface-2 text-muted">
        <Icon size={18} aria-hidden />
      </span>
      <div className="min-w-0 flex-1">
        <p className="text-xs text-faint">
          {categoryLabel(slot.category)}
          {slot.isPinned && <span className="ml-2 font-medium text-[var(--accent)]">Pinned</span>}
        </p>
        <p className="truncate font-medium text-fg" title={part.name}>
          {part.name}
        </p>
        {specs && <p className="truncate text-xs text-muted">{specs}</p>}
        {reason && (
          <div data-testid="part-reasons" className="mt-1.5">
            <Tip className="bg-good/10 text-good" tip={reason.tip}>
              {reason.label}
            </Tip>
          </div>
        )}
      </div>
      <div className="flex shrink-0 flex-col items-end gap-1.5">
        <span className="text-sm font-medium tabular-nums text-fg">{formatPln(part.price)}</span>
        {top.scoreSource !== 'None' && (
          <span
            role="img"
            aria-label={scoreLabel}
            title={scoreLabel}
            className="h-1 w-16 overflow-hidden rounded-full bg-surface-2"
          >
            <span className="block h-full rounded-full bg-[var(--accent)]" style={{ width: `${Math.round(top.performanceScore * 100)}%` }} />
          </span>
        )}
      </div>
      {url ? (
        <a
          href={url}
          target="_blank"
          rel="noreferrer"
          aria-label={`Open ${part.name} on x-kom`}
          className="shrink-0 text-faint transition hover:text-fg"
        >
          <ExternalLink size={16} />
        </a>
      ) : (
        <span className="w-4 shrink-0" />
      )}
    </li>
  )
}
