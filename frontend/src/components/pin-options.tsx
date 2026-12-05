import { useState } from 'react'
import { ChevronDown } from 'lucide-react'
import type { ComponentDto } from '@/lib/types'
import { getAllComponents } from '@/lib/api'
import { categoryLabel, formatPln } from '@/lib/format'
import { pinPart, searchParts, unpinPart } from '@/lib/pins'
import { cn } from '@/lib/utils'

function Chevron({ open }: { open: boolean }) {
  return <ChevronDown size={14} aria-hidden className={cn('transition', open && 'rotate-180')} />
}

export function PinOptions({ pins, onChange }: { pins: ComponentDto[]; onChange: (pins: ComponentDto[]) => void }) {
  const [open, setOpen] = useState(false)
  const [pinOpen, setPinOpen] = useState(false)
  const [parts, setParts] = useState<ComponentDto[] | null>(null)
  const [loadError, setLoadError] = useState<string | null>(null)
  const [query, setQuery] = useState('')

  function togglePins() {
    setPinOpen(!pinOpen)
    if (!parts) {
      getAllComponents().then(setParts, (e: unknown) =>
        setLoadError(e instanceof Error ? e.message : 'Could not load parts.'),
      )
    }
  }

  const results = parts ? searchParts(parts, query) : []

  return (
    <div className="mx-auto w-[85%] rounded-b-[10px] border border-t-0 border-line bg-surface-2 text-sm">
      <button
        type="button"
        aria-expanded={open}
        onClick={() => setOpen(!open)}
        className="flex w-full cursor-pointer items-center justify-end gap-1 px-4 py-2 text-muted hover:text-fg"
      >
        Options
        <Chevron open={open} />
      </button>

      {open && (
        <ul className="border-t border-line">
          <li>
            <button
              type="button"
              aria-expanded={pinOpen}
              onClick={togglePins}
              className="flex w-full cursor-pointer items-center justify-between px-4 py-2.5 text-fg"
            >
              Build around parts
              <span className="flex items-center gap-1 text-muted">
                {pins.length === 0 ? 'None' : `${pins.length} ${pins.length === 1 ? 'part' : 'parts'}`}
                <Chevron open={pinOpen} />
              </span>
            </button>

            {pinOpen && (
              <div className="space-y-2 px-4 pb-3">
                {pins.length > 0 && (
                  <ul className="flex flex-wrap gap-1.5">
                    {pins.map((p) => (
                      <li key={p.id} className="flex items-center gap-1.5 rounded-md bg-surface px-2 py-1 text-xs">
                        <span className="text-faint">{categoryLabel(p.category)}</span>
                        <span className="font-medium text-fg">{p.name}</span>
                        <span className="text-muted tabular-nums">{formatPln(p.price)}</span>
                        <button
                          type="button"
                          aria-label={`Unpin ${p.name}`}
                          onClick={() => onChange(unpinPart(pins, p.id))}
                          className="cursor-pointer text-faint hover:text-fg"
                        >
                          ✕
                        </button>
                      </li>
                    ))}
                  </ul>
                )}

                <input
                  type="search"
                  value={query}
                  onChange={(e) => setQuery(e.target.value)}
                  placeholder="Search all parts"
                  aria-label="Search parts"
                  className="w-full rounded-md border border-line bg-surface px-3 py-2 text-fg outline-none focus:border-[var(--accent)]"
                />
                {loadError && <p className="text-bad">{loadError}</p>}
                {query.trim() && parts && results.length === 0 && <p className="text-faint">No parts found.</p>}
                {results.length > 0 && (
                  <ul className="divide-y divide-line rounded-md bg-surface">
                    {results.map((p) => (
                      <li key={p.id}>
                        <button
                          type="button"
                          onClick={() => {
                            onChange(pinPart(pins, p))
                            setQuery('')
                          }}
                          className="flex w-full cursor-pointer items-center justify-between gap-3 px-3 py-2 text-left hover:bg-surface-2"
                        >
                          <span className="truncate text-fg">{p.name}</span>
                          <span className="shrink-0 text-xs text-muted tabular-nums">
                            {categoryLabel(p.category)} · {formatPln(p.price)}
                          </span>
                        </button>
                      </li>
                    ))}
                  </ul>
                )}
              </div>
            )}
          </li>
        </ul>
      )}
    </div>
  )
}
