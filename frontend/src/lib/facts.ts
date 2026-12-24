import { specList, specOf, type BuildRow, type FilledRow, type SlotCategory } from './build'
import type { RecommendationResult } from './types'

export interface Fact {
  value: string
  label: string
}

type Maybe = Fact | null

const fact = (value: string | null, label: string, unit = ''): Maybe => (value ? { value: value + unit, label } : null)

function driveSize(gb: number): string {
  if (gb < 1000) return `${gb} GB`
  return `${Math.round((gb / (gb % 1024 ? 1000 : 1024)) * 10) / 10} TB`
}

const MODULE_WORDS: Record<string, string> = { 2: 'two', 4: 'four', 8: 'eight' }

export function partFacts(row: FilledRow, rows: BuildRow[], power: RecommendationResult['power']): Fact[] {
  const own = (key: string) => specOf(rows, row.category, key)
  const of = (category: SlotCategory, key: string) => specOf(rows, category, key)

  const facts: Record<SlotCategory, () => Maybe[]> = {
    Gpu: () => {
      const room = of('Case', 'MaxGpuLength')
      return [
        fact(own('VRAM'), 'video memory', ' GB'),
        fact(own('TDP'), 'power', ' W'),
        fact(own('Length'), room ? `of ${room} the case takes` : 'length', ' mm'),
      ]
    },
    Cpu: () => {
      const socket = own('Socket')
      return [
        fact(own('Cores'), 'cores'),
        fact(own('BoostClock'), 'boost clock', ' GHz'),
        fact(socket, socket === of('Motherboard', 'Socket') ? 'same as the board' : 'socket'),
      ]
    },
    Ram: () => {
      const capacity = own('Capacity')
      const modules = own('Modules')
      const slots = of('Motherboard', 'RamSlots')
      const layout =
        modules === '1' ? 'one module' : modules ? `${MODULE_WORDS[modules] ?? modules} modules of ${Number(capacity) / Number(modules)}` : 'capacity'
      return [
        fact(capacity, layout, ' GB'),
        fact(own('Speed'), 'MT/s'),
        modules && slots ? fact(`${modules} of ${slots}`, 'slots used') : fact(own('Type'), 'type'),
      ]
    },
    Ssd: () => {
      const capacity = own('Capacity')
      const link = own('Interface') ?? ''
      const nvme = link.match(/PCIe NVMe (\d\.\d)/)
      return [
        fact(capacity && driveSize(Number(capacity)), 'capacity'),
        nvme ? fact(`PCIe ${nvme[1]}`, 'NVMe') : fact(link.includes('SATA') ? 'SATA' : null, 'interface'),
        fact(own('FormFactor'), 'form factor'),
      ]
    },
    Motherboard: () => [fact(own('Socket'), 'socket'), fact(own('RamType'), 'memory'), fact(own('RamSlots'), 'memory slots')],
    Cooler: () => {
      const socket = of('Cpu', 'Socket')
      const water = own('WaterCooled')
      return [
        fact(own('RadiatorSize'), 'radiator', ' mm'),
        fact(own('Height'), 'tall', ' mm'),
        fact(water && (water === 'True' ? 'Liquid' : 'Air'), 'cooling'),
        fact(socket && specList(own('CpuSockets')).includes(socket) ? socket : null, 'supported socket'),
      ]
    },
    Psu: () => [
      fact(own('Wattage'), 'power', ' W'),
      fact(power?.requiredWatts ? `${Math.round(power.requiredWatts)} W` : null, 'this build needs'),
      fact(own('Efficiency'), 'efficiency'),
    ],
    Case: () => [
      fact(own('MaxGpuLength'), 'longest card', ' mm'),
      fact(own('MaxCoolerHeight'), 'tallest cooler', ' mm'),
      fact(own('FormFactor')?.replace(' hidden connector', '') ?? null, 'size'),
    ],
  }

  return facts[row.category]()
    .filter((f) => f !== null)
    .slice(0, 3)
}
