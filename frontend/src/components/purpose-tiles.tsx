import { useLayoutEffect, useRef } from 'react'
import { GamePicker } from '@/components/game-picker'
import { PickRow } from '@/components/pick-row'
import { togglePick } from '@/lib/games'
import { taskNeeds } from '@/lib/tasks'
import type { GameOption, TaskOption } from '@/lib/types'
import { PixelIcon } from '@/pixel/pixel-icon'
import type { PixelPurpose } from '@/pixel/palette'
import './purpose-tiles.css'

const TILES = [
  { purpose: 'Gaming', tile: 'px-tile-gaming', sign: 'px-sign-gaming' },
  { purpose: 'Work', tile: 'px-tile-work', sign: 'px-sign-work' },
] as const

export function PurposeTiles({
  purpose,
  onChoose,
  budget,
  allGames,
  games,
  onGames,
  gamesFirst,
  gamesOpen,
  onGamesOpen,
  allTasks,
  tasks,
  onTasks,
}: {
  purpose: PixelPurpose
  onChoose: (purpose: PixelPurpose) => void
  budget: number
  allGames: GameOption[]
  games: GameOption[]
  onGames: (games: GameOption[]) => void
  gamesFirst: GameOption[]
  gamesOpen: boolean
  onGamesOpen: (open: boolean) => void
  allTasks: TaskOption[]
  tasks: TaskOption[]
  onTasks: (tasks: TaskOption[]) => void
}) {
  const doors = useRef<HTMLDivElement>(null)
  const gaming = useRef<HTMLDivElement>(null)
  const list = useRef<HTMLDivElement>(null)

  // Both ends in px, so CSS can animate the height: 70 above the open list, 18 below it.
  useLayoutEffect(() => {
    doors.current!.style.height = gamesOpen ? `${88 + list.current!.offsetHeight}px` : ''
  })

  return (
    <div ref={doors} role="group" aria-label="Purpose" className="doors mt-5" data-open={gamesOpen}>
      {TILES.map((t) => (
        <div
          key={t.purpose}
          ref={t.purpose === 'Gaming' ? gaming : undefined}
          className={`px-tile ${t.tile}`}
          data-active={t.purpose === purpose}
        >
          <span className={`px-sign ${t.sign}`} />
          <button
            type="button"
            id={`purpose-${t.purpose}`}
            aria-pressed={t.purpose === purpose}
            onClick={() => onChoose(t.purpose)}
            className="absolute inset-0 flex cursor-pointer flex-col items-start rounded-[14px] p-[18px] -outline-offset-4"
          >
            <PixelIcon name={t.purpose} className="door-icon h-9 w-auto" />
            <span className="door-title mt-3.5 text-xl leading-[30px] font-semibold">{t.purpose}</span>
          </button>
          {t.purpose === 'Gaming' ? (
            <GamePicker
              tile={gaming}
              list={list}
              all={allGames}
              picked={games}
              first={gamesFirst}
              budget={budget}
              active={purpose === 'Gaming'}
              open={gamesOpen}
              onOpenChange={onGamesOpen}
              onPicked={onGames}
            />
          ) : (
            <>
              <span aria-hidden="true" className="door-vertical">
                Work
              </span>
              <div className="door-layer door-few" inert={purpose !== 'Work' || gamesOpen} role="group" aria-label="Work tasks">
                <div className="grid">
                  {allTasks.map((task) => (
                    <PickRow
                      key={task.id}
                      option={task}
                      picked={tasks.some((p) => p.id === task.id)}
                      budget={budget}
                      from="from "
                      note={taskNeeds(task)}
                      onToggle={() => onTasks(togglePick(tasks, task))}
                    />
                  ))}
                </div>
              </div>
            </>
          )}
        </div>
      ))}
    </div>
  )
}
