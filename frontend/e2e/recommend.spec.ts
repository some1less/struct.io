import { expect, test } from '@playwright/test'

const API_BASE = process.env.VITE_API_BASE ?? 'http://localhost:8080'

test('first load: controls come from /api/config and a complete build renders', async ({
  page,
  request,
}) => {
  const config = await (await request.get(`${API_BASE}/api/config`)).json()

  await page.goto('/')

  await expect(page.getByRole('slider', { name: 'Budget' })).toHaveAttribute(
    'aria-valuemin',
    String(config.minBudget),
  )
  // exact: build rows are buttons too, and part names like "TUF GAMING" would match
  await expect(page.getByRole('button', { name: 'Gaming', exact: true })).toHaveAttribute('aria-pressed', 'true')
  await expect(page.getByText('Complete build')).toBeVisible()
  await expect(page.getByRole('heading', { name: /the build · 8 parts/i })).toBeVisible()
  const reasons = page.getByTestId('part-reasons')
  await expect(reasons.first()).toBeVisible()
  await reasons.first().locator('.chip').first().hover()
  const tip = page.getByRole('tooltip').filter({ visible: true })
  await expect(tip).toBeVisible()
  await expect(tip).not.toBeEmpty()
})

test('Work sends purpose Work and renders the new build', async ({ page }) => {
  await page.goto('/')
  await expect(page.getByText('Complete build')).toBeVisible()

  await expect(page.getByText('For gaming')).toBeVisible()

  await page.getByRole('button', { name: 'Work', exact: true }).click()
  const stale = page.getByRole('status').filter({ hasText: 'Settings changed' })
  await expect(stale).toContainText('Gaming')

  const response = page.waitForResponse('**/api/algorithms/recommend')
  await stale.getByRole('button', { name: 'Update build' }).click()

  expect((await (await response).json()).purpose).toBe('Work')
  await expect(page.getByText('For work')).toBeVisible()
  await expect(stale).toHaveCount(0)
})
