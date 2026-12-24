import { describe, expect, it } from 'vitest'
import { buildRows, filledRow, type SlotCategory } from './build'
import { partFacts } from './facts'
import type { RecommendationResult, SlotRecommendation } from './types'
import { result, slot } from './test-fixtures'

function facts(category: SlotCategory, slots: SlotRecommendation[], power: RecommendationResult['power'] = null) {
  const rows = buildRows(result(slots))
  return partFacts(filledRow(rows, category)!, rows, power).map((f) => `${f.value} | ${f.label}`)
}

describe('partFacts', () => {
  it('graphics card, against the case', () => {
    const gpu = slot('Gpu', { VRAM: '12', TDP: '200', Length: '250' })
    expect(facts('Gpu', [gpu, slot('Case', { MaxGpuLength: '400' })])).toEqual([
      '12 GB | video memory',
      '200 W | power',
      '250 mm | of 400 the case takes',
    ])
    expect(facts('Gpu', [gpu])[2]).toBe('250 mm | length')
  })

  it('processor, against the board', () => {
    const cpu = slot('Cpu', { Cores: '8', BoostClock: '5.1', Socket: 'AM5' })
    expect(facts('Cpu', [cpu, slot('Motherboard', { Socket: 'AM5' })])).toEqual(['8 | cores', '5.1 GHz | boost clock', 'AM5 | same as the board'])
    expect(facts('Cpu', [cpu])[2]).toBe('AM5 | socket')
  })

  it('memory', () => {
    const ram = slot('Ram', { Capacity: '32', Modules: '2', Speed: '6000', Type: 'DDR5' })
    expect(facts('Ram', [ram, slot('Motherboard', { RamSlots: '4' })])).toEqual(['32 GB | two modules of 16', '6000 | MT/s', '2 of 4 | slots used'])
    expect(facts('Ram', [slot('Ram', { Capacity: '16', Modules: '1', Type: 'DDR4' })])).toEqual(['16 GB | one module', 'DDR4 | type'])
    expect(facts('Ram', [slot('Ram', { Capacity: '16' })])).toEqual(['16 GB | capacity'])
  })

  it.each([
    ['512', '512 GB'],
    ['1000', '1 TB'],
    ['1024', '1 TB'],
    ['2000', '2 TB'],
    ['4096', '4 TB'],
  ])('drive of %s GB reads %s', (Capacity, text) => {
    expect(facts('Ssd', [slot('Ssd', { Capacity })])).toEqual([`${text} | capacity`])
  })

  it('drive interface', () => {
    expect(facts('Ssd', [slot('Ssd', { Interface: 'PCIe NVMe 4.0 x4', FormFactor: 'M.2' })])).toEqual(['PCIe 4.0 | NVMe', 'M.2 | form factor'])
    expect(facts('Ssd', [slot('Ssd', { Interface: '2,5" SATA' })])).toEqual(['SATA | interface'])
  })

  it('motherboard', () => {
    expect(facts('Motherboard', [slot('Motherboard', { Socket: 'AM5', RamType: 'DDR5', RamSlots: '4' })])).toEqual([
      'AM5 | socket',
      'DDR5 | memory',
      '4 | memory slots',
    ])
  })

  it('cooler', () => {
    const cpu = slot('Cpu', { Socket: 'AM5' })
    expect(facts('Cooler', [slot('Cooler', { Height: '150', WaterCooled: 'False', CpuSockets: 'AM4, AM5' }), cpu])).toEqual([
      '150 mm | tall',
      'Air | cooling',
      'AM5 | supported socket',
    ])
    expect(facts('Cooler', [slot('Cooler', { RadiatorSize: '240', WaterCooled: 'True' }), cpu])).toEqual(['240 mm | radiator', 'Liquid | cooling'])
  })

  it('power supply, against the need', () => {
    const psu = slot('Psu', { Wattage: '650', Efficiency: '80+ Gold' })
    expect(facts('Psu', [psu], { psuWatts: 650, requiredWatts: 480.4 })).toEqual(['650 W | power', '480 W | this build needs', '80+ Gold | efficiency'])
  })

  it('case, without the side panel text', () => {
    const specs = { MaxGpuLength: '400', MaxCoolerHeight: '170', FormFactor: 'Middle Tower hidden connector', SidePanel: 'Szkło hartowane' }
    expect(facts('Case', [slot('Case', specs)])).toEqual(['400 mm | longest card', '170 mm | tallest cooler', 'Middle Tower | size'])
  })

  it('skips a missing or "0" spec', () => {
    expect(facts('Gpu', [slot('Gpu', { VRAM: '0', TDP: '200' })])).toEqual(['200 W | power'])
    expect(facts('Case', [slot('Case')])).toEqual([])
  })
})
