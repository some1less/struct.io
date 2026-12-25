import { describe, expect, it } from 'vitest'
import { buildRows, filledRow, SLOT_ORDER, specOf } from './build'
import { ALL_CATEGORIES, result, slot } from './test-fixtures'

describe('buildRows', () => {
  it('gives eight rows in screen order, whatever the API order', () => {
    const rows = buildRows(result(ALL_CATEGORIES.map((c) => slot(c))))
    expect(rows.map((r) => r.category)).toEqual([...SLOT_ORDER])
    expect(rows.every((r) => 'top' in r)).toBe(true)
  })

  it('puts an HDD into the drive row', () => {
    const rows = buildRows(result([slot('Hdd')]))
    expect(filledRow(rows, 'Ssd')?.top.component.name).toBe('Test Hdd')
  })

  it('keeps a failed slot of a partial build, with the API reason in plain words', () => {
    const partial = result([slot('Cpu')], {
      isSuccess: false,
      failedSlots: [{ category: 'Gpu', reason: 'Could not find a compatible Gpu within 840 zł.', blockedByIds: [] }],
    })
    const rows = buildRows(partial)
    expect(rows).toHaveLength(8)
    expect(rows[0]).toEqual({ category: 'Gpu', missing: 'Could not find a compatible graphics card within 840 zł.', blocked: false })
    expect(filledRow(rows, 'Gpu')).toBeUndefined()
  })

  const withoutCard = ALL_CATEGORIES.filter((c) => c !== 'Gpu').map((c) => slot(c))

  it('gives seven rows for a build the answer has no card slot in', () => {
    const rows = buildRows(result(withoutCard))
    expect(rows.map((r) => r.category)).toEqual(SLOT_ORDER.filter((c) => c !== 'Gpu'))
  })

  it('keeps the card row when the card is a failed slot, even without a reason', () => {
    const rows = buildRows(result(withoutCard, { failedSlots: [{ category: 'Gpu', reason: '', blockedByIds: [] }] }))
    expect(rows).toHaveLength(8)
    expect(rows[0]).toEqual({ category: 'Gpu', missing: 'The engine gave no reason.', blocked: false })
  })

  it('says so when the engine gave no reason for another slot', () => {
    expect(buildRows(result([]))[0]).toEqual({ category: 'Cpu', missing: 'The engine gave no reason.', blocked: false })
  })
})

describe('a slot the user’s parts rule out', () => {
  // The test processor has the id 1.
  const missing = (category: string, blockedByIds: number[], cpuSpecs: Record<string, string> = { Socket: 'sTR5' }) => {
    const failedSlots = [{ category, reason: `No ${category} we can recommend fits Test Cpu.`, blockedByIds }]
    const rows = buildRows(result([slot('Cpu', cpuSpecs, { isPinned: true })], { failedSlots }))
    return rows.find((r) => r.category === category)
  }

  it('names the socket when only the processor rules out the board', () => {
    expect(missing('Motherboard', [1])).toEqual({
      category: 'Motherboard',
      missing: 'No motherboard in the catalog has the sTR5 socket. Your processor needs it.',
      blocked: true,
    })
  })

  it.each([
    ['another category', 'Cooler', [1], undefined, 'No cooler we can recommend fits Test Cpu.'],
    ['two causes', 'Motherboard', [1, 2], undefined, 'No motherboard we can recommend fits Test Cpu.'],
    ['another part as the cause', 'Motherboard', [2], undefined, 'No motherboard we can recommend fits Test Cpu.'],
    ['no socket in the spec', 'Motherboard', [1], {}, 'No motherboard we can recommend fits Test Cpu.'],
  ])('keeps the engine’s reason for %s', (_, category, ids, specs, text) => {
    expect(missing(category, ids, specs)).toEqual({ category, missing: text, blocked: true })
  })
})

describe('specOf', () => {
  it('skips a missing or "0" spec', () => {
    const rows = buildRows(result([slot('Gpu', { VRAM: '0', TDP: '200' })]))
    expect(specOf(rows, 'Gpu', 'VRAM')).toBeNull()
    expect(specOf(rows, 'Gpu', 'Length')).toBeNull()
    expect(specOf(rows, 'Cpu', 'TDP')).toBeNull()
    expect(specOf(rows, 'Gpu', 'TDP')).toBe('200')
  })
})
