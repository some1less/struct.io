import { describe, expect, it } from 'vitest'
import { categoryLabel, formatPln, productUrl } from './format'

describe('productUrl', () => {
  it('keeps an https product link', () => {
    expect(productUrl('https://www.x-kom.pl/p/1.html')).toBe('https://www.x-kom.pl/p/1.html')
  })

  it.each([null, undefined, '', 'http://x-kom.pl/p/1.html', 'javascript:alert(1)'])(
    'drops %s',
    (url) => {
      expect(productUrl(url)).toBeNull()
    },
  )
})

describe('formatPln', () => {
  const plain = (v: number) => formatPln(v).replace(/\s/g, ' ')

  it('shows whole amounts without grosze', () => {
    expect(plain(8903)).toBe('8 903 zł')
    expect(plain(8903.004)).toBe('8 903 zł')
  })

  it('shows grosze when the amount is not whole', () => {
    expect(plain(8903.5)).toBe('8 903,50 zł')
    expect(plain(531.69)).toBe('531,69 zł')
  })
})

describe('categoryLabel', () => {
  it('uses the names of the design', () => {
    expect(['Gpu', 'Cpu', 'Ram', 'Ssd', 'Hdd', 'Motherboard', 'Cooler', 'Psu', 'Case'].map(categoryLabel)).toEqual([
      'Graphics card', 'Processor', 'Memory', 'Drive', 'Drive', 'Motherboard', 'Cooler', 'Power supply', 'Case',
    ])
  })
})
