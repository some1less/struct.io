export type Cell = readonly [x: number, y: number]

/** '#' marks a filled cell of a bitmap. */
export function cells(rows: readonly string[]): Cell[] {
  return rows.flatMap((row, y) => [...row].flatMap((c, x): Cell[] => (c === '#' ? [[x, y]] : [])))
}
