import { useCallback, useEffect, useMemo, useState } from 'react'
import {
  AlertCircle,
  Box,
  Boxes,
  Briefcase,
  Building2,
  CircuitBoard,
  Cpu,
  ExternalLink,
  Fan,
  Gamepad2,
  HardDrive,
  Loader2,
  MemoryStick,
  MonitorPlay,
  Power,
  type LucideIcon,
} from 'lucide-react'
import type { AppConfig, ComponentDto, Purpose, RecommendationRequest, RecommendationResult, SlotRecommendation } from '@/lib/types'
import { getComponent, getConfig, getRecommendation, PURPOSE_DEFAULT_BUDGET, PURPOSE_LABEL } from '@/lib/api'
import { balanceLabel, readBottleneck, STATUS_BLURB, type BottleneckStatus } from '@/lib/bottleneck'
import { explainSlot, type Reason } from '@/lib/explain'
import { categoryLabel, formatPln, productUrl, sortByCategory, specSheet, topPart } from '@/lib/format'
import { inputsChanged } from '@/lib/outdated'
import { loadPins, refreshPins, savePins } from '@/lib/pins'
import { PinOptions } from '@/components/pin-options'
import { Slider } from '@/components/ui/slider'
import { Tip } from '@/components/ui/tip'
import { BalanceScale } from '@/components/ui/balance-scale'
import { cn } from '@/lib/utils'

const MAX_BUDGET = 25000

const PURPOSE_ICON: Record<Purpose, LucideIcon> = {
  Gaming: Gamepad2,
  Work: Briefcase,
  Office: Building2,
}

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
  const [config, setConfig] = useState<AppConfig | null>(null)
  const [purpose, setPurpose] = useState<Purpose>('Gaming')
  const [budget, setBudget] = useState<number>(PURPOSE_DEFAULT_BUDGET.Gaming)
  const [savedPins] = useState(loadPins)
  const [pins, setPins] = useState<ComponentDto[]>(savedPins)
  const [droppedPins, setDroppedPins] = useState(0)
  const [result, setResult] = useState<RecommendationResult | null>(null)
  const [builtFor, setBuiltFor] = useState<RecommendationRequest | null>(null)
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState<string | null>(null)

  // State is set only in promise callbacks, so the mount effect below never sets state synchronously.
  const fetchRecommendation = useCallback(
    (b: number, p: Purpose, pinned: ComponentDto[]) => {
      const req: RecommendationRequest = { budget: b, purpose: p, pinnedComponentIds: pinned.map((c) => c.id) }
      return getRecommendation(req)
        .then(
          (r) => {
            setResult(r)
            setBuiltFor(req)
          },
          (e: unknown) => {
            setResult(null)
            setBuiltFor(req)
            setError(e instanceof Error ? e.message : 'Something went wrong.')
          },
        )
        .finally(() => setLoading(false))
    },
    [],
  )

  useEffect(() => savePins(pins), [pins])

  const outdated = useMemo(
    () => inputsChanged(builtFor, { budget, purpose, pinnedComponentIds: pins.map((c) => c.id) }),
    [builtFor, budget, purpose, pins],
  )

  useEffect(() => {
    getConfig().then(setConfig, (e: unknown) =>
      setError(e instanceof Error ? e.message : 'Could not load engine config.'),
    )
  }, [])

  // Build once on first load so the page isn't empty (loading starts true).
  // If the API is down, saved pins are kept; the build call below reports the error.
  useEffect(() => {
    void refreshPins(savedPins, getComponent)
      .catch(() => savedPins)
      .then((current) => {
        setPins(current)
        setDroppedPins(savedPins.length - current.length)
        return fetchRecommendation(PURPOSE_DEFAULT_BUDGET.Gaming, 'Gaming', current)
      })
  }, [fetchRecommendation, savedPins])

  function build() {
    setLoading(true)
    setError(null)
    void fetchRecommendation(budget, purpose, pins)
  }

  function choosePurpose(p: Purpose) {
    setPurpose(p)
    setBudget(PURPOSE_DEFAULT_BUDGET[p])
  }

  return (
    <div className="min-h-dvh">
      <main className="mx-auto flex max-w-2xl flex-col gap-6 px-4 py-12 sm:py-16">
        <header className="text-center">
          <div className="mx-auto mb-4 grid h-12 w-12 place-items-center rounded-2xl bg-fg text-white shadow-sm">
            <Boxes size={24} />
          </div>
          <h1 className="text-3xl font-semibold tracking-tight text-fg sm:text-4xl">Struct</h1>
          <p className="mt-2 text-muted">Complete, compatible PC builds for your budget.</p>
        </header>

        {config && (
          <div>
          <section className="card p-5 sm:p-6">
            <div role="group" aria-label="Purpose" className="grid grid-cols-3 gap-1 rounded-xl bg-surface-2 p-1">
              {config.purposes.map((p) => {
                const Icon = PURPOSE_ICON[p]
                const active = p === purpose
                return (
                  <button
                    key={p}
                    type="button"
                    aria-pressed={active}
                    onClick={() => choosePurpose(p)}
                    className={cn(
                      'flex cursor-pointer items-center justify-center gap-2 rounded-lg px-3 py-2.5 text-sm font-medium transition',
                      active ? 'bg-surface text-fg shadow-sm' : 'text-muted hover:text-fg',
                    )}
                  >
                    <Icon size={16} aria-hidden />
                    <span>{PURPOSE_LABEL[p]}</span>
                  </button>
                )
              })}
            </div>

            <div className="mt-6">
              <div className="mb-3 flex items-baseline justify-between">
                <span className="text-sm font-medium text-muted">Budget</span>
                <span className="text-2xl font-semibold tabular-nums text-fg">{formatPln(budget)}</span>
              </div>
              <Slider value={budget} min={config.minBudget} max={MAX_BUDGET} step={100} onValueChange={setBudget} />
              <div className="mt-2 flex justify-between text-xs text-faint tabular-nums">
                <span>{formatPln(config.minBudget)}</span>
                <span>{formatPln(MAX_BUDGET)}</span>
              </div>
            </div>

            <button
              type="button"
              onClick={build}
              disabled={loading}
              className="mt-6 flex w-full cursor-pointer items-center justify-center gap-2 rounded-xl bg-[var(--accent)] px-4 py-3 font-medium text-white shadow-sm transition hover:brightness-110 disabled:cursor-wait disabled:opacity-70"
            >
              {loading && <Loader2 size={18} className="animate-spin" aria-hidden />}
              {loading ? 'Building…' : 'Build it'}
            </button>
          </section>
          <PinOptions pins={pins} budget={budget} onChange={setPins} />
          {droppedPins > 0 && (
            <p role="status" className="mt-2 text-center text-sm text-muted">
              {droppedPins === 1
                ? 'A saved pin is no longer in the catalog and was removed.'
                : `${droppedPins} saved pins are no longer in the catalog and were removed.`}
            </p>
          )}
          </div>
        )}

        {(error || (result && config)) && (
          <div className={cn('flex flex-col gap-2 transition-opacity', outdated && 'opacity-50')}>
            {outdated && (
              <p role="status" className="text-center text-sm text-muted">
                Inputs changed — press Build it
              </p>
            )}
            {error && (
              <div role="alert" className="flex items-center gap-2 rounded-xl border border-bad/30 bg-bad/5 p-4 text-sm text-bad">
                <AlertCircle size={16} aria-hidden />
                {error}
              </div>
            )}
            {result && config && <Result result={result} config={config} />}
          </div>
        )}

        {!result && loading && (
          <div className="card grid place-items-center p-12 text-sm text-faint">Building your PC…</div>
        )}

        <footer className="text-center text-xs text-faint">
          Multi-start local search over x-kom prices (26 Nov 2026) · performance from PassMark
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
