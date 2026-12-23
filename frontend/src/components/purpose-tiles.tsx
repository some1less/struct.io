import { PixelIcon } from '@/pixel/pixel-icon'
import type { PixelPurpose } from '@/pixel/palette'
import type { Point } from '@/pixel/wave'

const TILES = [
  { purpose: 'Gaming', tile: 'px-tile-gaming', sign: 'px-sign-gaming' },
  { purpose: 'Work', tile: 'px-tile-work', sign: 'px-sign-work' },
] as const

export function PurposeTiles({
  purpose,
  onChoose,
}: {
  purpose: PixelPurpose
  /** `from` is the centre of the pressed tile, in viewport coordinates. */
  onChoose: (purpose: PixelPurpose, from: Point) => void
}) {
  return (
    <div role="group" aria-label="Purpose" className="mt-5 grid grid-cols-2 gap-3">
      {TILES.map((t) => (
        <div key={t.purpose} className={`px-tile ${t.tile} h-[168px]`} data-active={t.purpose === purpose}>
          <span className={`px-sign ${t.sign}`} />
          <button
            type="button"
            id={`purpose-${t.purpose}`}
            aria-pressed={t.purpose === purpose}
            onClick={(e) => {
              const r = e.currentTarget.getBoundingClientRect()
              onChoose(t.purpose, { x: r.x + r.width / 2, y: r.y + r.height / 2 })
            }}
            className="absolute inset-0 flex cursor-pointer flex-col items-start rounded-[14px] p-[18px] -outline-offset-4"
          >
            <PixelIcon name={t.purpose} className="h-9 w-auto" />
            <span className="mt-3.5 text-xl leading-[30px] font-semibold">{t.purpose}</span>
          </button>
        </div>
      ))}
    </div>
  )
}
