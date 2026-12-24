import { useMemo, useState, type KeyboardEvent, type Ref } from 'react'
import { Reveal } from '@/components/ui/reveal'
import { categoryLabel, formatPln } from '@/lib/format'
import { searchParts, slotOf, type PartSearch as Found } from '@/lib/pins'
import type { ComponentDto } from '@/lib/types'
import { cn } from '@/lib/utils'

const NOTHING: Found = { results: [], total: 0 }

export function PartSearch({
  parts,
  failed,
  pins,
  onChoose,
  inputRef,
}: {
  parts: ComponentDto[] | null
  failed: boolean
  pins: ComponentDto[]
  onChoose: (part: ComponentDto) => void
  inputRef: Ref<HTMLInputElement>
}) {
  const [query, setQuery] = useState('')
  const [active, setActive] = useState(0)
  const typed = !!query.trim()

  const found = useMemo(() => (parts ? searchParts(parts, query) : NOTHING), [parts, query])
  // The last non-empty search stays on screen while the list closes, so closing animates like opening.
  const [shown, setShown] = useState<Found | null>(null)
  if (typed && parts && found !== shown) setShown(found)
  const { results, total } = shown ?? NOTHING
  const current = typed ? results[active] : undefined
  const groups = results.reduce<{ slot: string; items: ComponentDto[] }[]>((acc, p) => {
    const last = acc.at(-1)
    if (last?.slot === slotOf(p.category)) last.items.push(p)
    else acc.push({ slot: slotOf(p.category), items: [p] })
    return acc
  }, [])

  function choose(part: ComponentDto) {
    onChoose(part)
    setQuery('')
  }

  function onKeyDown(e: KeyboardEvent<HTMLInputElement>) {
    if (e.key === 'Escape') {
      if (!query) return
      e.preventDefault()
      setQuery('')
    } else if (!typed) {
      return
    } else if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault()
      const next = Math.max(0, Math.min(active + (e.key === 'ArrowDown' ? 1 : -1), results.length - 1))
      setActive(next)
      if (results[next]) document.getElementById(`pin-option-${results[next].id}`)?.scrollIntoView({ block: 'nearest' })
    } else if (e.key === 'Enter' && current) {
      e.preventDefault()
      choose(current)
    }
  }

  return (
    <div className="overflow-hidden rounded-[10px] border border-line bg-surface focus-within:border-(--px-accent)">
      <input
        ref={inputRef}
        type="text"
        role="combobox"
        aria-label="Search parts"
        aria-autocomplete="list"
        aria-expanded={typed && results.length > 0}
        aria-controls="pin-results"
        aria-activedescendant={current ? `pin-option-${current.id}` : undefined}
        autoComplete="off"
        value={query}
        onChange={(e) => {
          setQuery(e.target.value)
          setActive(0)
        }}
        onKeyDown={onKeyDown}
        placeholder={pins.length ? 'Add another part' : 'Search a part, for example RTX 5070 or Ryzen 7'}
        className="w-full bg-transparent px-3 py-2.5 outline-none placeholder:text-faint"
      />
      <Reveal open={typed}>
        <div className="border-t border-line p-1">
          {!parts && (
            <p role="status" className="px-2 py-1.5 text-faint">
              {failed ? 'Could not load the parts. Close and open My parts to try again.' : 'Loading parts…'}
            </p>
          )}
          {parts && shown && results.length === 0 && <p className="px-2 py-1.5 text-faint">No parts found.</p>}
          <ul id="pin-results" role="listbox" aria-label="Matching parts">
            {groups.map((g) => (
              <li key={g.slot} role="group" aria-label={categoryLabel(g.slot)}>
                <div aria-hidden className="px-2 pt-1.5 pb-0.5 text-xs font-semibold text-faint">
                  {categoryLabel(g.slot)}
                </div>
                <ul role="presentation">
                  {g.items.map((p) => {
                    const own = pins.find((x) => slotOf(x.category) === g.slot)
                    return (
                      <li
                        key={p.id}
                        id={`pin-option-${p.id}`}
                        role="option"
                        aria-selected={p === current}
                        onMouseEnter={() => setActive(results.indexOf(p))}
                        onMouseDown={(e) => e.preventDefault()}
                        onClick={() => choose(p)}
                        className={cn('flex cursor-pointer gap-3 rounded-md px-2 py-1.5', p === current && 'bg-surface-2')}
                      >
                        <span className="min-w-0 flex-1 truncate" title={p.name}>
                          {p.name}
                        </span>
                        {own && (
                          <span className="self-center text-xs whitespace-nowrap text-faint">
                            {own.id === p.id ? 'added' : 'replaces yours'}
                          </span>
                        )}
                        <span className="whitespace-nowrap tabular-nums">{formatPln(p.price)}</span>
                      </li>
                    )
                  })}
                </ul>
              </li>
            ))}
          </ul>
          {total > results.length && (
            <p className="px-2 py-1.5 text-faint">
              {results.length} of {total} shown. Type more to narrow it.
            </p>
          )}
        </div>
      </Reveal>
    </div>
  )
}
