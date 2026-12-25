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
  const name = <span className="truncate">{option.name}</span>
  const price = tooDear && (
    <small className="ml-auto text-xs tabular-nums">
      {from}
      {formatPln(option.minBudget)}
    </small>
  )
  return (
    <button
      type="button"
      className={note === undefined ? 'game-row' : 'game-row game-row-noted'}
      title={option.name}
      aria-pressed={!tooDear && picked}
      disabled={tooDear}
      onClick={onToggle}
    >
      {note === undefined ? (
        <>
          {name}
          {price}
        </>
      ) : (
        <span className="min-w-0 flex-1">
          <span className="flex items-baseline gap-2">
            {name}
            {price}
          </span>
          <span className="block text-xs leading-4 font-normal opacity-75">{note}</span>
        </span>
      )}
    </button>
  )
}
