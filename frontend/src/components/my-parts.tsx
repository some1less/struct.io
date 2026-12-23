import { useEffect, useRef, useState } from 'react'
import { PartSearch } from '@/components/part-search'
import { Reveal } from '@/components/ui/reveal'
import { getAllComponents } from '@/lib/api'
import { categoryLabel, formatPln } from '@/lib/format'
import { pinPart, pinsTotal, unpinPart } from '@/lib/pins'
import type { ComponentDto } from '@/lib/types'
import { cn } from '@/lib/utils'
import { PixelIcon } from '@/pixel/pixel-icon'

export function MyParts({
  open,
  onOpenChange,
  pins,
  onChange,
  budget,
}: {
  open: boolean
  onOpenChange: (open: boolean) => void
  pins: ComponentDto[]
  onChange: (pins: ComponentDto[]) => void
  budget: number
}) {
  const [parts, setParts] = useState<ComponentDto[] | null>(null)
  const [failed, setFailed] = useState(false)
  const fetching = useRef(false)
  const panel = useRef<HTMLDivElement>(null)
  const toggle = useRef<HTMLButtonElement>(null)
  const search = useRef<HTMLInputElement>(null)

  useEffect(() => {
    if (!open || parts || fetching.current) return
    fetching.current = true
    getAllComponents()
      .then(setParts, () => setFailed(true))
      .finally(() => {
        fetching.current = false
      })
  }, [open, parts])

  useEffect(() => {
    if (!open) return
    const close = () => {
      setFailed(false)
      onOpenChange(false)
    }
    // composedPath still holds a row that the click has already removed.
    const outside = (e: Event) => !e.composedPath().includes(panel.current!)
    // Capture phase: a button outside that opens the panel runs after this and wins.
    const onClick = (e: MouseEvent) => outside(e) && close()
    // Keyboard only: closing on the focus of a mouse press would move the layout before the click.
    const onFocus = (e: FocusEvent) => outside(e) && (e.target as Element).matches(':focus-visible') && close()
    const onKeyDown = (e: KeyboardEvent) => {
      if (e.key !== 'Escape' || e.defaultPrevented) return
      close()
      toggle.current?.focus()
    }
    document.addEventListener('click', onClick, true)
    document.addEventListener('focusin', onFocus)
    document.addEventListener('keydown', onKeyDown)
    return () => {
      document.removeEventListener('click', onClick, true)
      document.removeEventListener('focusin', onFocus)
      document.removeEventListener('keydown', onKeyDown)
    }
  }, [open, onOpenChange])

  const total = pinsTotal(pins)
  const over = total > budget
  const has = pins.length > 0

  return (
    <div ref={panel} className="mt-3 rounded-[14px] bg-surface-2">
      <button
        ref={toggle}
        id="my-parts"
        type="button"
        aria-expanded={open}
        onClick={() => {
          if (open) setFailed(false)
          onOpenChange(!open)
        }}
        className="flex w-full cursor-pointer items-center gap-3.5 rounded-[14px] px-[18px] py-[13px]"
      >
        <span className={cn('w-[27px] transition-colors', has ? 'text-fg' : 'text-muted')}>
          <PixelIcon name="parts" className="h-[22px] w-auto" />
        </span>
        <b className={cn('text-base font-semibold whitespace-nowrap', has ? 'text-fg' : 'text-muted')}>My parts</b>
        <span className="ml-auto min-w-0 truncate font-medium text-muted">
          {open ? 'Done' : has ? pins.map((p) => categoryLabel(p.category)).join(', ') : 'Add parts you already have'}
        </span>
      </button>

      <Reveal open={open}>
        <div className="grid grid-cols-1 gap-2.5 px-[18px] pb-[18px]">
          <p className="text-[13px] text-muted">Lock parts you already chose. The rest is built around them.</p>
          {has && (
            <p className={cn('text-[13px] tabular-nums', over ? 'font-medium text-warn' : 'text-muted')}>
              These parts cost {formatPln(total)} of {formatPln(budget)}.{over && ' Raise the budget or remove a part.'}
            </p>
          )}
          {has && (
            <ul className="divide-y divide-line overflow-hidden rounded-[10px] border border-line bg-surface">
              {pins.map((p) => (
                <li key={p.id} className="flex items-center gap-3 py-2 pr-2 pl-3">
                  <span className="w-[100px] shrink-0 text-faint">{categoryLabel(p.category)}</span>
                  <span className="min-w-0 flex-1 truncate" title={p.name}>
                    {p.name}
                  </span>
                  <span className="whitespace-nowrap tabular-nums">{formatPln(p.price)}</span>
                  <button
                    type="button"
                    aria-label={`Remove ${p.name}`}
                    onClick={() => {
                      onChange(unpinPart(pins, p.id))
                      search.current?.focus({ preventScroll: true })
                    }}
                    className="grid size-[26px] cursor-pointer place-items-center rounded-md text-faint hover:bg-surface-2 hover:text-bad"
                  >
                    <PixelIcon name="x" className="w-2.5" />
                  </button>
                </li>
              ))}
            </ul>
          )}
          <PartSearch
            parts={parts}
            failed={failed}
            pins={pins}
            onChoose={(part) => onChange(pinPart(pins, part))}
            inputRef={search}
          />
        </div>
      </Reveal>
    </div>
  )
}
