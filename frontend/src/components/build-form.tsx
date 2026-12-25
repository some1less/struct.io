import type { Ref } from 'react'
import { MyParts } from '@/components/my-parts'
import { PurposeTiles } from '@/components/purpose-tiles'
import { Slider } from '@/components/ui/slider'
import { budgetError, MAX_BUDGET } from '@/lib/budget'
import { formatPln } from '@/lib/format'
import type { AppConfig, ComponentDto, GameOption, TaskOption } from '@/lib/types'
import { cn } from '@/lib/utils'
import type { PixelPurpose } from '@/pixel/palette'

// The field takes 6 digits at most, so there is one comma to replace.
const group = (n: number) => n.toLocaleString('en-US').replace(',', ' ')

export function BuildForm({
  config,
  purpose,
  onPurpose,
  budget,
  onBudget,
  budgetRef,
  pins,
  onPins,
  partsOpen,
  onPartsOpen,
  games,
  onGames,
  gamesFirst,
  gamesOpen,
  onGamesOpen,
  tasks,
  onTasks,
  loading,
  onBuild,
}: {
  config: AppConfig | null
  purpose: PixelPurpose
  onPurpose: (purpose: PixelPurpose) => void
  /** 0 means an empty field. */
  budget: number
  onBudget: (budget: number) => void
  budgetRef: Ref<HTMLInputElement>
  pins: ComponentDto[]
  onPins: (pins: ComponentDto[]) => void
  partsOpen: boolean
  onPartsOpen: (open: boolean) => void
  games: GameOption[]
  onGames: (games: GameOption[]) => void
  gamesFirst: GameOption[]
  gamesOpen: boolean
  onGamesOpen: (open: boolean) => void
  tasks: TaskOption[]
  onTasks: (tasks: TaskOption[]) => void
  loading: boolean
  onBuild: () => void
}) {
  // Without the config the minimum is unknown, and the API still rejects a low budget.
  const min = config?.minBudget ?? 0
  const error = budgetError(budget, min)
  const invalid = error !== '' || budget === 0
  const text = budget ? group(budget) : ''

  return (
    <section className="card p-7">
      <div className="flex items-center justify-between">
        <span className="font-medium text-muted">Budget</span>
        <label className="flex cursor-text items-baseline gap-1.5 rounded-xl border border-line px-3.5 py-1 text-2xl leading-9 font-semibold focus-within:border-(--px-accent) focus-within:ring-3 focus-within:ring-(--px-accent)/15">
          <input
            ref={budgetRef}
            inputMode="numeric"
            aria-label="Budget in zł"
            aria-invalid={invalid}
            value={text}
            onChange={(e) => onBudget(Number(e.target.value.replace(/\D/g, '').slice(0, 6)))}
            style={{ width: `${Math.max(1, text.length) + 0.2}ch` }}
            className="text-right tabular-nums outline-none"
          />
          zł
        </label>
      </div>
      <div className="mt-3.5 mb-1">
        <Slider
          label="Budget slider"
          value={Math.min(MAX_BUDGET, Math.max(min, budget))}
          min={min}
          max={MAX_BUDGET}
          onValueChange={onBudget}
        />
      </div>
      <div className="flex justify-between text-xs text-faint tabular-nums">
        <span>{config && formatPln(min)}</span>
        <span>{formatPln(MAX_BUDGET)}</span>
      </div>

      <PurposeTiles
        purpose={purpose}
        onChoose={onPurpose}
        budget={budget}
        allGames={config?.games ?? []}
        games={games}
        onGames={onGames}
        gamesFirst={gamesFirst}
        gamesOpen={gamesOpen}
        onGamesOpen={onGamesOpen}
        allTasks={config?.tasks ?? []}
        tasks={tasks}
        onTasks={onTasks}
      />
      <p role="status" className="text-[13px] text-bad not-empty:mt-1">
        {error}
      </p>
      <MyParts open={partsOpen} onOpenChange={onPartsOpen} pins={pins} onChange={onPins} budget={budget} />

      <button
        type="button"
        onClick={onBuild}
        disabled={loading || invalid}
        className={cn(
          'px-mosaic mt-6 w-full rounded-xl px-6 py-3.5 text-center text-base font-semibold',
          loading && 'px-busy',
          invalid && 'px-off',
        )}
      >
        {loading ? 'Building…' : 'Build it'}
      </button>
    </section>
  )
}
