import { useRef, type RefObject } from 'react'
import { flushSync } from 'react-dom'
import { formatPln } from '@/lib/format'
import { byBudget, closedRows, fits, toggleGame } from '@/lib/games'
import type { GameOption } from '@/lib/types'
import { useDismiss } from '@/lib/use-dismiss'

// The Radix slider is not an <input>.
const CLICKABLE = 'button, input, label, a, [data-orientation]'

export function GamePicker({
  tile,
  list,
  all,
  picked,
  first,
  budget,
  active,
  open,
  onOpenChange,
  onPicked,
}: {
  tile: RefObject<HTMLDivElement | null>
  list: RefObject<HTMLDivElement | null>
  all: GameOption[]
  picked: GameOption[]
  /** The games that lead the closed list. */
  first: GameOption[]
  budget: number
  active: boolean
  open: boolean
  onOpenChange: (open: boolean) => void
  onPicked: (picked: GameOption[]) => void
}) {
  const more = useRef<HTMLButtonElement>(null)
  const done = useRef<HTMLButtonElement>(null)

  // The pressed button disappears, so the focus goes to its counterpart.
  function move(next: boolean) {
    flushSync(() => onOpenChange(next))
    ;(next ? done : more).current?.focus({ preventScroll: true })
  }

  useDismiss(open, tile, (byEscape) => (byEscape ? move(false) : onOpenChange(false)), CLICKABLE)

  const pickedIds = new Set(picked.map((g) => g.id))
  const count = picked.filter((g) => fits(g, budget)).length
  const { near, far } = byBudget(all, budget)

  const row = (game: GameOption, from = '') => {
    const tooDear = !fits(game, budget)
    return (
      <button
        key={game.id}
        type="button"
        className="game-row"
        title={game.name}
        aria-pressed={!tooDear && pickedIds.has(game.id)}
        disabled={tooDear}
        onClick={() => onPicked(toggleGame(picked, game))}
      >
        <span className="truncate">{game.name}</span>
        {tooDear && (
          <small className="ml-auto text-xs tabular-nums">
            {from}
            {formatPln(game.minBudget)}
          </small>
        )}
      </button>
    )
  }
  const rowsOf = (games: GameOption[], columns: number) => ({ gridTemplateRows: `repeat(${Math.ceil(games.length / columns)}, auto)` })

  return (
    <>
      <button
        ref={done}
        type="button"
        onClick={() => move(false)}
        className="door-done absolute top-5 right-[18px] cursor-pointer rounded-lg px-3.5 py-1.5 leading-[21px] font-semibold shadow-[inset_0_0_0_2px_#ffffff80] hover:bg-[#ffffff1f]"
      >
        Done
      </button>

      <div className="door-layer door-few" inert={!active || open}>
        <div className="grid">{closedRows(all, first).map((g) => row(g, 'from '))}</div>
        {(active ? all.length > 0 : all.length > 5) && (
          <button ref={more} type="button" className="game-more" aria-expanded={open} onClick={() => move(true)}>
            {active ? `All ${all.length} games${count ? ` · ${count} picked` : ''}` : `and ${all.length - 5} more`}
          </button>
        )}
      </div>

      <div ref={list} className="door-layer door-all" inert={!open} role="group" aria-label="Games">
        {near.length > 0 && (
          <>
            <h4 className="mb-0.5 text-xs leading-[18px] font-semibold tabular-nums opacity-85">
              {near.length} {near.length > 1 ? 'games' : 'game'} for {formatPln(budget)}
            </h4>
            <div className="game-grid game-near" style={rowsOf(near, 3)}>
              {near.map((g) => row(g))}
            </div>
          </>
        )}
        {far.length > 0 && (
          <>
            <h4 className={`mb-0.5 text-xs leading-[18px] font-semibold opacity-85 ${near.length ? 'mt-4' : ''}`}>
              Need a bigger budget
            </h4>
            <div className="game-grid game-far" style={rowsOf(far, 2)}>
              {far.map((g) => row(g))}
            </div>
          </>
        )}
      </div>
    </>
  )
}
