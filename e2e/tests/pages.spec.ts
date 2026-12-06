import { expect, test } from '@playwright/test';
import { VIEWPORTS, settled, shoot, watch } from './helpers';

const PAGES: Array<[string, string]> = [
  ['home', '/?q=https://registry.npmjs.org/express'],
  ['home-missing', '/?q=pypi.org/simple/requests'],
  ['ecosystem', '/ecosystems/npm'],
  ['domains', '/domains'],
  ['links', '/links'],
  ['setup', '/setup'],
  ['status', '/status'],
  ['not-found', '/no/such/page'],
];

for (const [viewportName, viewport] of Object.entries(VIEWPORTS)) {
  for (const theme of ['light', 'dark'] as const) {
    for (const [name, path] of PAGES) {
      test(`${name} ${viewportName} ${theme}`, async ({ page }, info) => {
        const problems = await watch(page);
        await page.setViewportSize(viewport);
        await page.emulateMedia({ colorScheme: theme });
        await page.goto(path);
        await settled(page);
        await expect(page.locator('body')).toHaveClass(
          theme === 'dark' ? /bp6-dark/ : /^(?!.*bp6-dark)/,
        );
        // Nothing sticks out sideways on a phone.
        const overflow = await page.evaluate(
          () => document.documentElement.scrollWidth - window.innerWidth,
        );
        expect(overflow, 'horizontal overflow').toBeLessThanOrEqual(0);
        await shoot(page, info, `${viewportName}-${theme}-${name}`);
        expect(problems).toEqual([]);
      });
    }
  }
}
