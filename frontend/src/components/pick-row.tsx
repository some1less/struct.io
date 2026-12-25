import { formatPln } from '@/lib/format'
import { fits } from '@/lib/games'
import type { GameOption } from '@/lib/types'

/** A row of the games list or of the work tasks, styled in purpose-tiles.css. */
export function PickRow({
  option,
  picked,
  budget,
  onToggle,
  from = '',
  note,
}: {
  option: GameOption
  picked: boolean
  budget: number
  onToggle: () => void
  from?: string
  /** A second line under the name. */
  note?: string
}) {
  const tooDear = !fits(option, budget)
  return (
    <button
      type="button"
      className={note ? 'game-row game-row-noted' : 'game-row'}
      title={option.name}
      aria-pressed={!tooDear && picked}
      disabled={tooDear}
      onClick={onToggle}
    >
      <span className="truncate">{option.name}</span>
      {tooDear && (
        <small className="ml-auto text-xs tabular-nums">
          {from}
          {formatPln(option.minBudget)}
        </small>
      )}
      {note && <span className="game-note text-xs leading-4 font-normal opacity-90">{note}</span>}
    </button>
  )
}
