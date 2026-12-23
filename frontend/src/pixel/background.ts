import { createLoop, watchReducedMotion } from './motion'
import type { PixelPurpose } from './palette'
import { createCodeScene, createSnowScene, type Scene } from './scenes'
import { createWave, drawWave, type Point, type Wave } from './wave'

export function createBackground(canvas: HTMLCanvasElement) {
  const g = canvas.getContext('2d')!
  const scenes: Record<PixelPurpose, Scene> = { Gaming: createSnowScene(), Work: createCodeScene() }
  let width = 0
  let height = 0
  let purpose: PixelPurpose | null = null
  let paused = false
  let wave: Wave | null = null

  const draw = (dt: number, now: number) => {
    if (!purpose) return
    if (wave && drawWave(g, wave, width, height, dt, now)) return
    wave = null
    scenes[purpose].draw(g, dt)
  }
  const loop = createLoop(draw)
  const motion = watchReducedMotion(sync)
  const moving = () => !paused && !motion.reduced

  function sync() {
    if (!moving()) wave = null
    loop.run(moving() && purpose !== null)
    if (!moving()) draw(0, 0)
  }

  function resize() {
    const dpr = window.devicePixelRatio || 1
    width = window.innerWidth
    height = window.innerHeight
    canvas.width = width * dpr
    canvas.height = height * dpr
    canvas.style.width = `${width}px`
    canvas.style.height = `${height}px`
    g.setTransform(dpr, 0, 0, dpr, 0, 0)
    for (const scene of Object.values(scenes)) scene.resize(width, height, dpr)
    if (!moving()) draw(0, 0)
  }

  resize()
  window.addEventListener('resize', resize)

  return {
    update(next: PixelPurpose, waveFrom: Point | null, pause: boolean) {
      paused = pause
      if (purpose && next !== purpose && waveFrom && moving()) {
        wave = createWave(waveFrom, scenes[purpose], scenes[next], next)
      }
      purpose = next
      sync()
    },
    destroy() {
      loop.run(false)
      motion.stop()
      window.removeEventListener('resize', resize)
    },
  }
}
