import { expect, test, type APIRequestContext, type Page } from '@playwright/test'
import { formatPln } from '../src/lib/format'
import type { AppConfig, ComponentDto, GameOption, RecommendationResult } from '../src/lib/types'

const API_BASE = process.env.VITE_API_BASE ?? 'http://localhost:8080'
const RECOMMEND = '**/api/algorithms/recommend'

// Part rows only: each name starts with its slot.
const ROW = /^(Graphics card|Processor|Memory|Drive|Motherboard|Cooler|Power supply|Case)/

const buildButton = (page: Page) => page.getByRole('button', { name: 'Build it' })
const budgetField = (page: Page) => page.getByRole('textbox', { name: 'Budget in zł' })
const tile = (page: Page, name: string) => page.getByRole('group', { name: 'Purpose' }).getByRole('button', { name })
const gpuOf = (result: RecommendationResult) => result.slots.find((s) => s.category === 'Gpu')!.recommendations[0].component

/** Opens the page and returns the answer behind the first build. */
async function open(page: Page): Promise<RecommendationResult> {
  const response = page.waitForResponse(RECOMMEND)
  await page.goto('/')
  const result = await (await response).json()
  await expect(page.getByRole('button', { name: ROW })).toHaveCount(8)
  return result
}

/** Presses "Build it" or "Try again" and returns what was sent and what came back. */
async function send(page: Page, name = 'Build it') {
  const response = page.waitForResponse(RECOMMEND)
  await page.getByRole('button', { name }).click()
  const answer = await response
  return { sent: answer.request().postDataJSON(), result: (await answer.json()) as RecommendationResult }
}

/** Answers the next builds with the real one, changed. */
async function alter(page: Page, change: (result: RecommendationResult) => void, status?: number) {
  await page.unroute(RECOMMEND)
  await page.route(RECOMMEND, async (route) => {
    const response = await route.fetch()
    const result = await response.json()
    change(result)
    await route.fulfill({ response, status: status ?? response.status(), json: result })
  })
}

async function catalog(request: APIRequestContext) {
  const all: ComponentDto[] = []
  for (let page = 1; ; page++) {
    const batch: ComponentDto[] = await (await request.get(`${API_BASE}/api/components?page=${page}&pageSize=100`)).json()
    all.push(...batch)
    if (batch.length < 100) return all
  }
}

async function pin(page: Page, part: ComponentDto) {
  await page.getByRole('combobox', { name: 'Search parts' }).fill(part.name)
  const name = part.name.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')
  await page.getByRole('option', { name: new RegExp(`^${name} ?(added|replaces yours)? ?\\d`) }).first().click()
  await expect(page.getByRole('button', { name: `Remove ${part.name}` })).toBeVisible()
}

test('first load: controls come from /api/config and a complete build renders', async ({ page, request }) => {
  const config = await (await request.get(`${API_BASE}/api/config`)).json()

  const result = await open(page)

  await expect(page.getByRole('slider', { name: 'Budget slider' })).toHaveAttribute('aria-valuemin', String(config.minBudget))
  await expect(tile(page, 'Gaming')).toHaveAttribute('aria-pressed', 'true')
  await expect(page.getByText('Complete gaming build. All eight parts fit together.')).toBeVisible()
  await expect(page.getByText(formatPln(result.actualTotalPrice), { exact: true })).toBeVisible()

  const gpu = gpuOf(result)
  await expect(page.getByRole('button', { name: /^Graphics card/ })).toHaveAttribute('aria-pressed', 'true')
  await expect(page.getByRole('heading', { level: 3, name: gpu.name })).toBeVisible()
  const link = page.getByRole('link', { name: 'Open on x-kom' })
  if (gpu.sourceUrl?.startsWith('https://')) await expect(link).toHaveAttribute('href', gpu.sourceUrl)
  else await expect(link).toHaveCount(0)
  // The headline is drawn only once its font has loaded.
  const painted = `[document.querySelector('h1 canvas')].some((c) =>
    c.getContext('2d').getImageData(0, 0, c.width, c.height).data.some((v, i) => i % 4 === 3 && v > 0))`
  await expect.poll(() => page.evaluate<boolean>(painted)).toBe(true)
  // The first build never moves the page.
  expect(await page.evaluate<number>('scrollY')).toBe(0)
})

test('Work sends purpose Work, shows the new build and scrolls to it', async ({ page }) => {
  await open(page)

  await tile(page, 'Work').click()
  const { sent, result } = await send(page)

  expect(sent.purpose).toBe('Work')
  await expect(page.getByText(/^Work build\./)).toBeAttached()
  await expect(page.getByText(formatPln(result.actualTotalPrice), { exact: true })).toBeInViewport()
  expect(await page.evaluate<number>('scrollY')).toBeGreaterThan(0)
  // The pressed button was disabled, yet the keyboard goes on from the answer.
  await expect(page.locator('body')).not.toBeFocused()
  await page.keyboard.press('Tab')
  await expect(page.getByRole('button', { name: ROW }).first()).toBeFocused()
})

test('My parts by keyboard: add a part, then Escape closes the search and the panel', async ({ page, request }) => {
  const part = (await catalog(request)).find((c) => c.category === 'Ram')!
  await open(page)
  const toggle = page.getByRole('button', { name: /^My parts/ })
  const search = page.getByRole('combobox', { name: 'Search parts' })

  await toggle.press('Enter')
  await expect(search).toBeVisible()
  await page.keyboard.press('Tab')
  await expect(search).toBeFocused()
  await page.keyboard.type(part.name)
  await expect(search).toHaveAttribute('aria-expanded', 'true')
  await page.keyboard.press('ArrowDown')
  await page.keyboard.press('Enter')
  await expect(page.getByRole('button', { name: /^Remove / })).toHaveCount(1)

  await page.keyboard.type(part.name)
  await expect(search).toHaveAttribute('aria-expanded', 'true')
  await page.keyboard.press('Escape')
  await expect(search).toHaveValue('')
  await expect(toggle).toHaveAttribute('aria-expanded', 'true')
  await page.keyboard.press('Escape')
  await expect(toggle).toHaveAttribute('aria-expanded', 'false')
  await expect(toggle).toBeFocused()
})

test('an empty, too low or too high budget sends nothing', async ({ page, request }) => {
  const config = await (await request.get(`${API_BASE}/api/config`)).json()
  await open(page)
  let sent = 0
  page.on('request', (r) => {
    if (r.url().endsWith('/api/algorithms/recommend')) sent++
  })

  for (const [typed, message] of [
    ['', `Minimum is ${formatPln(config.minBudget)}`],
    ['100', `Minimum is ${formatPln(config.minBudget)}`],
    ['99999', `Maximum is ${formatPln(25000)}`],
  ]) {
    await budgetField(page).fill(typed)
    await expect(page.getByText(message)).toBeVisible()
    await expect(buildButton(page)).toBeDisabled()
    await budgetField(page).press('Enter')
    // Not a forced click: in WebKit it lands while the page scrolls back to the caret.
    await buildButton(page).dispatchEvent('click')
  }
  expect(sent).toBe(0)
})

test('inputs changed during a build: the result is for the sent request, Undo restores it', async ({ page }) => {
  const first = await open(page)
  let release = () => {}
  const held = new Promise<void>((resolve) => (release = resolve))
  await page.route(RECOMMEND, async (route) => {
    await held
    await route.continue()
  })

  await budgetField(page).fill('12000')
  const response = page.waitForResponse(RECOMMEND)
  await buildButton(page).click()
  await expect(page.getByRole('button', { name: 'Building…' })).toBeDisabled()
  await budgetField(page).fill('5000')
  await tile(page, 'Work').click()
  // The old build stays, and there is no notice yet.
  await expect(page.getByText(formatPln(first.actualTotalPrice), { exact: true })).toBeVisible()
  await expect(page.getByRole('button', { name: 'Undo' })).toBeHidden()

  release()
  expect((await response).request().postDataJSON()).toMatchObject({ budget: 12000, purpose: 'Gaming' })
  await expect(page.getByText(`left from ${formatPln(12000)}`)).toBeVisible()
  await expect(page.getByText(/^Gaming build\./)).toBeAttached()
  await expect(page.getByText('Budget and purpose changed.')).toBeVisible()

  await page.getByRole('button', { name: 'Undo' }).click()
  await expect(budgetField(page)).toHaveValue('12 000')
  await expect(tile(page, 'Gaming')).toHaveAttribute('aria-pressed', 'true')
  await expect(page.getByRole('button', { name: 'Undo' })).toBeHidden()

  // "Build it" is still disabled when Undo is pressed here, so it cannot take the focus.
  await budgetField(page).fill('100')
  await page.getByRole('button', { name: 'Undo' }).click()
  await expect(budgetField(page)).toBeFocused()
  await expect(budgetField(page)).toHaveValue('12 000')
})

test('server failure: "Try again" works and keeps the budget and the parts', async ({ page, request }) => {
  const part = (await catalog(request)).filter((c) => c.category === 'Ram').sort((a, b) => a.price - b.price)[0]
  await open(page)
  await page.getByRole('button', { name: /^My parts/ }).click()
  await pin(page, part)
  await budgetField(page).fill('12000')
  await page.route(RECOMMEND, (route) => route.abort())

  await buildButton(page).click()
  await expect(page.getByRole('heading', { name: 'The server does not answer' })).toBeVisible()

  // "Try again" must not send a budget the form refuses.
  await budgetField(page).fill('')
  let sentEmpty = false
  page.on('request', (r) => {
    if (r.url().endsWith('/api/algorithms/recommend')) sentEmpty = true
  })
  await page.getByRole('button', { name: 'Try again' }).click()
  await expect(budgetField(page)).toBeFocused()
  expect(sentEmpty).toBe(false)

  await budgetField(page).fill('12000')
  await page.unroute(RECOMMEND)
  const { sent } = await send(page, 'Try again')

  expect(sent).toEqual({ budget: 12000, purpose: 'Gaming', pinnedComponentIds: [part.id], games: [], tasks: [] })
  await expect(page.getByRole('button', { name: ROW })).toHaveCount(8)
  await expect(budgetField(page)).toHaveValue('12 000')
  await page.getByRole('button', { name: /^My parts/ }).click()
  await expect(page.getByRole('button', { name: `Remove ${part.name}` })).toBeVisible()
})

test('a pinned part that left the catalog is dropped on "Build it"', async ({ page, request }) => {
  const part = (await catalog(request)).filter((c) => c.category === 'Ram').sort((a, b) => a.price - b.price)[0]
  await open(page)
  await page.getByRole('button', { name: /^My parts/ }).click()
  await pin(page, part)
  await page.route(`**/api/components/${part.id}`, (route) => route.fulfill({ status: 404 }))

  const { sent } = await send(page)

  expect(sent.pinnedComponentIds).toEqual([])
  await expect(page.getByText('1 saved part is no longer in the catalog. We removed it from My parts.')).toBeVisible()
  await expect(page.getByRole('button', { name: `Remove ${part.name}` })).toBeHidden()
  await expect(page.getByRole('button', { name: ROW })).toHaveCount(8)
  await expect(page.getByRole('button', { name: 'Undo' })).toBeHidden()
})

test('parts with different sockets do not fit; removing one fixes the build', async ({ page, request }) => {
  const parts = (await catalog(request)).sort((a, b) => a.price - b.price)
  const boards = parts.filter((c) => c.category === 'Motherboard' && c.technicalSpecs.Socket)
  // The cheapest processor that some board takes, and the cheapest board that does not take it.
  const cpu = parts.find((c) => c.category === 'Cpu' && boards.some((b) => b.technicalSpecs.Socket === c.technicalSpecs.Socket))!
  const board = boards.find((b) => b.technicalSpecs.Socket !== cpu.technicalSpecs.Socket)!
  await open(page)
  const toggle = page.getByRole('button', { name: /^My parts/ })
  await toggle.click()
  await pin(page, cpu)
  await pin(page, board)
  await toggle.click()

  const answer = page.waitForResponse(RECOMMEND)
  await buildButton(page).click()
  const { message } = await (await answer).json()
  await expect(page.getByRole('heading', { name: 'Your parts do not fit together' })).toBeVisible()
  await expect(page.getByRole('alert')).toContainText(message)

  await page.getByRole('button', { name: 'Open My parts' }).press('Enter')
  await expect(toggle).toBeFocused()
  const remove = page.getByRole('button', { name: `Remove ${board.name}` })
  await expect(remove).toBeInViewport()
  await remove.click()
  await send(page)

  await expect(page.getByRole('button', { name: ROW })).toHaveCount(8)
  await expect(page.getByRole('button', { name: /^Processor.*my part/ })).toContainText(cpu.name)
})

test('the x-kom link shows for an https address only', async ({ page }) => {
  await open(page)
  const link = page.getByRole('link', { name: 'Open on x-kom' })

  await alter(page, (r) => (gpuOf(r).sourceUrl = 'https://www.x-kom.pl/p/test.html'))
  await send(page)
  await expect(link).toHaveAttribute('href', 'https://www.x-kom.pl/p/test.html')
  await expect(link).toHaveAttribute('target', '_blank')

  await alter(page, (r) => {
    gpuOf(r).sourceUrl = 'javascript:alert(1)'
    gpuOf(r).name = 'Card with a bad link'
  })
  await send(page)
  await expect(page.getByRole('heading', { name: 'Card with a bad link' })).toBeVisible()
  await expect(link).toHaveCount(0)
})

test('partial build: the empty slot says why in plain words', async ({ page }) => {
  await open(page)
  await alter(
    page,
    (r) => {
      r.actualTotalPrice -= gpuOf(r).price
      r.slots = r.slots.filter((s) => s.category !== 'Gpu')
      r.failedSlots = [{ category: 'Gpu', reason: 'Could not find a compatible Gpu within 840 zł.', blockedByIds: [] }]
      r.isSuccess = false
    },
    422,
  )

  await send(page)

  await expect(page.getByRole('button', { name: /^Graphics card.*Nothing fits/ })).toBeVisible()
  await expect(page.getByText('7 of 8 parts. There is no graphics card.')).toBeVisible()
  await expect(page.getByText('Could not find a compatible graphics card within 840 zł.')).toBeVisible()
  await expect(page.getByText(/compatible Gpu/)).toHaveCount(0)
  await page.getByRole('button', { name: 'Change the budget' }).click()
  await expect(budgetField(page)).toBeFocused()
  await expect(budgetField(page)).toBeInViewport()
})

const gameRow = (page: Page, game: GameOption) => page.getByRole('button', { name: game.name })
const allGames = (page: Page) => page.getByRole('button', { name: /^All \d+ games/ })
const doneButton = (page: Page) => page.getByRole('button', { name: 'Done', exact: true })

const configOf = async (request: APIRequestContext): Promise<AppConfig> => (await request.get(`${API_BASE}/api/config`)).json()
const gamesOf = async (request: APIRequestContext) => (await configOf(request)).games

/** Adds a game no budget of these tests reaches. */
async function withDearGame(page: Page) {
  const dear: GameOption = { id: 'test-game', name: 'Test Game', minBudget: 20000 }
  await page.route('**/api/config', async (route) => {
    const response = await route.fetch()
    const config: AppConfig = await response.json()
    await route.fulfill({ response, json: { ...config, games: [...config.games, dear] } })
  })
  return dear
}

test('a picked game is sent and counted; Work sends none', async ({ page, request }) => {
  const [game] = await gamesOf(request)
  await open(page)

  await gameRow(page, game).click()
  await expect(gameRow(page, game)).toHaveAttribute('aria-pressed', 'true')
  const gaming = await send(page)
  expect(gaming.sent.games).toEqual([game.id])
  await expect(page.locator('.status-strip')).toContainText('1 game picked')

  await tile(page, 'Work').click()
  const work = await send(page)
  expect(work.sent.games).toEqual([])
})

test('a picked game leads the closed list once the list closes', async ({ page, request }) => {
  const games = await gamesOf(request)
  const last = games.at(-1)!
  await open(page)
  const closed = page.locator('.door-few .game-row')
  await expect(closed.first()).toHaveText(games[0].name)

  await allGames(page).click()
  await page.getByRole('group', { name: 'Games' }).getByRole('button', { name: last.name }).click()
  await doneButton(page).click()

  await expect(closed.first()).toHaveText(last.name)
})

test('games by keyboard: Enter opens on Done, Space picks, Escape returns', async ({ page, request }) => {
  const [game] = await gamesOf(request)
  await open(page)

  await allGames(page).press('Enter')
  await expect(doneButton(page)).toBeFocused()
  const listed = page.getByRole('group', { name: 'Games' }).getByRole('button', { name: game.name })
  await listed.press('Space')
  await expect(listed).toHaveAttribute('aria-pressed', 'true')
  await page.keyboard.press('Escape')
  await expect(allGames(page)).toBeFocused()
  await expect(allGames(page)).toHaveText(/· 1 picked$/)
  await expect(allGames(page)).toHaveAttribute('aria-expanded', 'false')
})

test('the games list closes on a click on a control and on Tab out, not on the page', async ({ page }) => {
  await open(page)
  const list = page.getByRole('group', { name: 'Games' })
  const openList = async () => {
    await allGames(page).click()
    await expect(list).toBeVisible()
  }

  await openList()
  await page.mouse.click(20, 500)
  await expect(list).toBeVisible()

  await page.getByRole('slider', { name: 'Budget slider' }).click()
  await expect(list).toBeHidden()

  await openList()
  await budgetField(page).click()
  await expect(list).toBeHidden()
  await expect(budgetField(page)).toBeFocused()

  await openList()
  await page.getByRole('button', { name: /^My parts/ }).click()
  await expect(list).toBeHidden()
  await expect(page.getByRole('button', { name: /^My parts/ })).toHaveAttribute('aria-expanded', 'true')

  await openList()
  await expect(page.getByRole('button', { name: /^My parts/ })).toHaveAttribute('aria-expanded', 'false')
  await list.getByRole('button').last().focus()
  await page.keyboard.press('Tab')
  await expect(tile(page, 'Work')).toBeFocused()
  await expect(list).toBeHidden()
})

test('a pick above the budget is kept, shown unchecked and not sent', async ({ page }) => {
  const dear = await withDearGame(page)
  await open(page)
  await budgetField(page).fill('22000')
  await gameRow(page, dear).click()
  await expect(gameRow(page, dear)).toHaveAttribute('aria-pressed', 'true')

  await budgetField(page).fill('12000')
  await expect(gameRow(page, dear)).toBeDisabled()
  await expect(gameRow(page, dear)).toHaveAttribute('aria-pressed', 'false')
  await expect(gameRow(page, dear)).toContainText(`from ${formatPln(20000)}`)
  await expect(allGames(page)).not.toHaveText(/picked/)
  const { sent } = await send(page)
  expect(sent.games).toEqual([])

  await budgetField(page).fill('22000')
  await expect(gameRow(page, dear)).toHaveAttribute('aria-pressed', 'true')
})

test('Undo restores the picked games and hides itself', async ({ page, request }) => {
  const [game] = await gamesOf(request)
  await open(page)
  await gameRow(page, game).click()
  await send(page)

  await gameRow(page, game).click()
  await expect(page.getByText('Games changed.')).toBeVisible()
  await page.getByRole('button', { name: 'Undo' }).click()

  await expect(gameRow(page, game)).toHaveAttribute('aria-pressed', 'true')
  await expect(page.getByRole('button', { name: 'Undo' })).toBeHidden()
})

test('unmet games: the header names them and the strip counts them', async ({ page, request }) => {
  const [game] = await gamesOf(request)
  await open(page)
  await alter(page, (r) => (r.unmetGames = [game.id]))

  await send(page)

  await expect(page.getByText(`Complete gaming build, but below the minimum of ${game.name}.`)).toBeVisible()
  await expect(page.locator('.status-strip')).toContainText('Below the minimum of 1 game')
})

test('a refusal without parts offers the budget', async ({ page }) => {
  await open(page)
  await page.route(RECOMMEND, (route) => route.fulfill({ status: 400, json: { message: 'Test refusal.' } }))

  await buildButton(page).click()

  await expect(page.getByRole('heading', { name: 'We cannot build this' })).toBeVisible()
  await expect(page.getByRole('alert')).toContainText('Test refusal.')
  await page.getByRole('button', { name: 'Change the budget' }).click()
  await expect(budgetField(page)).toBeFocused()
})

const taskRows = (page: Page) => page.getByRole('group', { name: 'Work tasks' }).getByRole('button')

test('tasks: the rows come from the config, a pick is sent for Work only, Undo restores it', async ({ page, request }) => {
  const { tasks } = await configOf(request)
  await open(page)
  await budgetField(page).fill('12000')
  await tile(page, 'Work').click()
  await expect(taskRows(page)).toHaveText(tasks.map((t) => new RegExp(`^${t.name}`)))

  const row = taskRows(page).first()
  await row.click()
  await expect(row).toHaveAttribute('aria-pressed', 'true')
  expect((await send(page)).sent.tasks).toEqual([tasks[0].id])

  await tile(page, 'Gaming').click()
  expect((await send(page)).sent.tasks).toEqual([])

  await tile(page, 'Work').click()
  await send(page)
  await row.click()
  await expect(page.getByText('Tasks changed.')).toBeVisible()
  await page.getByRole('button', { name: 'Undo' }).click()
  await expect(row).toHaveAttribute('aria-pressed', 'true')
  await expect(page.getByRole('button', { name: 'Undo' })).toBeHidden()
})

test('a task without a card: seven parts, and the next build has a card again', async ({ page, request }) => {
  const task = (await configOf(request)).tasks.find((t) => !t.needsGpu && t.minRamGb > 0)!
  await open(page)
  await budgetField(page).fill('12000')
  await tile(page, 'Work').click()
  const row = taskRows(page).filter({ hasText: task.name })
  await row.click()

  await send(page)

  await expect(page.getByRole('button', { name: ROW })).toHaveCount(7)
  await expect(page.getByText('Not needed. The processor has its own graphics')).toBeVisible()
  await expect(page.getByText('Complete work build. All seven parts fit together.')).toBeVisible()
  await expect(page.locator('.status-strip')).toContainText('Complete: all 7 parts fit')
  await expect(page.getByRole('button', { name: /^Processor/ })).toHaveAttribute('aria-pressed', 'true')
  await expect(page.getByText('It has its own graphics, so the build needs no graphics card.')).toBeVisible()

  await row.click()
  await send(page)

  await expect(page.getByRole('button', { name: ROW })).toHaveCount(8)
  await expect(page.getByRole('button', { name: /^Graphics card/ })).toHaveAttribute('aria-pressed', 'true')
})

test('a board the pinned processor rules out: names the socket and opens My parts', async ({ page }) => {
  await open(page)
  let socket = ''
  await alter(
    page,
    (r) => {
      const cpu = r.slots.find((s) => s.category === 'Cpu')!.recommendations[0].component
      socket = cpu.technicalSpecs.Socket
      r.slots = r.slots.filter((s) => s.category !== 'Motherboard')
      r.failedSlots = [{ category: 'Motherboard', reason: `No Motherboard we can recommend fits ${cpu.name}.`, blockedByIds: [cpu.id] }]
      r.isSuccess = false
    },
    422,
  )
  await send(page)

  await page.getByRole('button', { name: /^Motherboard.*Nothing fits/ }).click()
  await expect(page.getByText(`No motherboard in the catalog has the ${socket} socket. Your processor needs it.`)).toBeVisible()
  await expect(page.getByRole('button', { name: 'Change the budget' })).toHaveCount(0)
  await page.getByRole('button', { name: 'Open My parts' }).press('Enter')

  const toggle = page.getByRole('button', { name: /^My parts/ })
  await expect(toggle).toBeFocused()
  await expect(toggle).toHaveAttribute('aria-expanded', 'true')
})

test('an unmet task: the header names it and the strip counts it', async ({ page, request }) => {
  const [task] = (await configOf(request)).tasks
  await open(page)
  await tile(page, 'Work').click()
  await alter(page, (r) => (r.unmetTasks = [task.id]))

  await send(page)

  await expect(page.getByText(`Complete work build, but below the minimum of ${task.name}.`)).toBeVisible()
  await expect(page.locator('.status-strip')).toContainText('Below the minimum of 1 task')
})

test('no processor and no card: the card row does not speak of the processor’s graphics', async ({ page, request }) => {
  // In the test catalog, the only processor for this board has no graphics.
  const board = (await catalog(request)).find((c) => c.name === 'MSI PRO B760M-A WIFI DDR5')!
  await open(page)
  await page.getByRole('button', { name: /^My parts/ }).click()
  await pin(page, board)
  await tile(page, 'Work').click()
  await taskRows(page).filter({ hasText: 'Office' }).click()

  await send(page)

  await expect(page.getByRole('button', { name: /^Processor.*Nothing fits/ })).toBeVisible()
  await expect(page.getByText('Not needed')).toBeVisible()
  await expect(page.getByText('has its own graphics')).toHaveCount(0)
})
