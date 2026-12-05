import { Fragment, useState, type KeyboardEvent, type ReactNode } from 'react'
import { ChevronDown, X } from 'lucide-react'
import type { ComponentDto } from '@/lib/types'
import { getAllComponents } from '@/lib/api'
import { categoryLabel, formatPln, sortByCategory } from '@/lib/format'
import { pinPart, searchParts, slotOf, unpinPart } from '@/lib/pins'
import { cn } from '@/lib/utils'

const LABEL = 'text-[11px] font-medium uppercase tracking-wide text-faint whitespace-nowrap'

// One tab per option; a new option is a new entry here and a new panel below.
const TABS = [{ id: 'pins', label: 'Build around parts' }] as const
type TabId = (typeof TABS)[number]['id']

function Chevron({ open }: { open: boolean }) {
  return (
    <ChevronDown
      size={14}
      aria-hidden
      className={cn('transition duration-500 motion-reduce:transition-none', open && 'rotate-180')}
    />
  )
}

function Reveal({ open, fast, children }: { open: boolean; fast?: boolean; children: ReactNode }) {
  return (
    <div
      inert={!open}
      className={cn(
        'grid transition-[grid-template-rows] ease-in-out motion-reduce:transition-none',
        fast ? 'duration-300' : 'duration-500',
        open ? 'grid-rows-[1fr]' : 'grid-rows-[0fr]',
      )}
    >
      <div className="overflow-hidden">{children}</div>
    </div>
  )
}

export function PinOptions({ pins, onChange }: { pins: ComponentDto[]; onChange: (pins: ComponentDto[]) => void }) {
  const [open, setOpen] = useState(false)
  const [tab, setTab] = useState<TabId>('pins')
  const [parts, setParts] = useState<ComponentDto[] | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [query, setQuery] = useState('')
  const [active, setActive] = useState(0)

  function toggleOptions() {
    setOpen(!open)
    if (!parts) {
      getAllComponents().then(setParts, (e: unknown) =>
        setLoadError(e instanceof Error ? e.message : 'Could not load parts.'),
      )
    }
  }

  const results = parts
    ? searchParts(parts, query).sort((a, b) => sortByCategory(a.category) - sortByCategory(b.category))
    : []

  function choose(part: ComponentDto) {
    onChange(pinPart(pins, part))
    setQuery('')
  }

  function onKeyDown(e: KeyboardEvent<HTMLInputElement>) {
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault()
      const step = e.key === 'ArrowDown' ? 1 : -1
      const next = Math.min(Math.max(active + step, 0), results.length - 1)
      setActive(next)
      if (results[next]) document.getElementById(`pin-option-${results[next].id}`)?.scrollIntoView({ block: 'nearest' })
    } else if (e.key === 'Enter' && results[active]) {
      e.preventDefault()
      choose(results[active])
    } else if (e.key === 'Escape') {
      setQuery('')
    }
  }

  return (
    <div className="mx-auto w-[94%] rounded-b-[10px] border border-t-0 border-[#d5d8de] bg-line text-sm">
      <button
        type="button"
        aria-expanded={open}
        onClick={toggleOptions}
        className="flex w-full cursor-pointer items-center justify-end gap-1 px-4 py-2 font-medium text-fg"
      >
        Options
        <Chevron open={open} />
      </button>

      <Reveal open={open}>
        <div className="border-t border-[#d5d8de]">
          <div role="tablist" aria-label="Options" className="flex gap-5 border-b border-[#d5d8de] px-4">
            {TABS.map((t) => (
              <button
                key={t.id}
                type="button"
                role="tab"
                id={`tab-${t.id}`}
                aria-selected={tab === t.id}
                aria-controls={`panel-${t.id}`}
                onClick={() => setTab(t.id)}
                className={cn(
                  '-mb-px flex cursor-pointer items-center gap-1.5 border-b-2 py-2.5 transition-colors',
                  tab === t.id ? 'border-[var(--accent)] text-fg' : 'border-transparent text-muted hover:text-fg',
                )}
              >
                {t.label}
                {t.id === 'pins' && pins.length > 0 && (
                  <span className="rounded-md bg-surface px-1.5 text-xs text-muted tabular-nums">{pins.length}</span>
                )}
              </button>
            ))}
          </div>

          {tab === 'pins' && (
            <div role="tabpanel" id="panel-pins" aria-labelledby="tab-pins">
              <div className="space-y-2.5 px-4 pt-3 pb-4">
                <p className="text-xs text-muted">Lock parts you already chose. The rest is built around them.</p>

                {pins.length > 0 && (
                  <ul className="divide-y divide-line overflow-hidden rounded-lg border border-line bg-surface">
                    {pins.map((p) => (
                      <li key={p.id} className="group flex items-center gap-3 px-3 py-2">
                        <span className={cn(LABEL, 'w-28 shrink-0')}>{categoryLabel(p.category)}</span>
                        <span className="min-w-0 flex-1 truncate text-fg">{p.name}</span>
                        <span className="text-muted tabular-nums">{formatPln(p.price)}</span>
                        <button
                          type="button"
                          aria-label={`Unpin ${p.name}`}
                          onClick={() => onChange(unpinPart(pins, p.id))}
                          className="cursor-pointer rounded p-0.5 text-faint transition-colors hover:text-bad focus-visible:text-bad"
                        >
                          <X size={14} aria-hidden />
                        </button>
                      </li>
                    ))}
                  </ul>
                )}

                <div className="overflow-hidden rounded-lg border border-line bg-surface focus-within:border-[var(--accent)]">
                  <input
                    type="search"
                    role="combobox"
                    aria-label="Search parts"
                    aria-autocomplete="list"
                    aria-expanded={results.length > 0}
                    aria-controls="pin-results"
                    aria-activedescendant={results[active] ? `pin-option-${results[active].id}` : undefined}
                    value={query}
                    onChange={(e) => {
                      setQuery(e.target.value)
                      setActive(0)
                    }}
                    onKeyDown={onKeyDown}
                    placeholder={pins.length ? 'Add another part' : 'Search a part, e.g. RTX 5070 or Ryzen 7'}
                    className="w-full bg-transparent px-3 py-2.5 text-fg outline-none placeholder:text-faint"
                  />

                  <Reveal open={!!query.trim()} fast>
                    <div className="border-t border-line">
                      {loadError && <p className="px-3 py-2 text-bad">{loadError}</p>}
                      {!parts && !loadError && (
                        <div role="status" aria-label="Loading parts" className="space-y-3 px-3 py-3">
                          {[72, 56, 80, 48].map((w) => (
                            <div key={w} className="flex items-center justify-between gap-6">
                              <div
                                className="h-3 animate-pulse rounded bg-line motion-reduce:animate-none"
                                style={{ width: `${w}%` }}
                              />
                              <div className="h-3 w-14 animate-pulse rounded bg-line motion-reduce:animate-none" />
                            </div>
                          ))}
                        </div>
                      )}
                      {parts && results.length === 0 && <p className="px-3 py-2 text-faint">No parts found.</p>}
                      {results.length > 0 && (
                        <ul
                          id="pin-results"
                          role="listbox"
                          className="max-h-72 overflow-y-auto overscroll-contain scroll-smooth py-1 motion-reduce:scroll-auto"
                        >
                          {results.map((p, i) => {
                            const replaces = pins.find((x) => slotOf(x.category) === slotOf(p.category) && x.id !== p.id)
                            return (
                              <Fragment key={p.id}>
                                {(i === 0 || results[i - 1].category !== p.category) && (
                                  <li role="presentation" className={cn(LABEL, 'px-3 pt-2 pb-1')}>
                                    {categoryLabel(p.category)}
                                  </li>
                                )}
                                <li
                                  id={`pin-option-${p.id}`}
                                  role="option"
                                  aria-selected={i === active}
                                  onMouseEnter={() => setActive(i)}
                                  onMouseDown={(e) => e.preventDefault()}
                                  onClick={() => choose(p)}
                                  className={cn(
                                    'mx-1 flex cursor-pointer items-center justify-between gap-3 rounded-md px-2 py-1.5',
                                    i === active && 'bg-surface-2',
                                  )}
                                >
                                  <span className="min-w-0 truncate text-fg">{p.name}</span>
                                  <span className="flex shrink-0 items-center gap-2 text-xs text-muted tabular-nums">
                                    {replaces && <span className="text-faint">replaces current</span>}
                                    {formatPln(p.price)}
                                  </span>
                                </li>
                              </Fragment>
                            )
                          })}
                        </ul>
                      )}
                    </div>
                  </Reveal>
                </div>
              </div>
            </div>
          )}
        </div>
      </Reveal>
    </div>
  )
}
