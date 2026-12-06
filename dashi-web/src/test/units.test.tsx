import { render } from '@testing-library/react';
import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { Markdown } from '../components/Markdown';
import { buildSearchItems, looksLikeAddress, searchItems } from '../lib/search';
import { summarizeEcosystem } from '../lib/status';
import { daysUntil, relativeTime } from '../lib/time';
import { installGuides } from '../setup/installSteps';
// @ts-expect-error: a plain Node script without types.
import { ICON_LIST, iconNameList } from '../../scripts/icon-names.mjs';
import * as fixtures from './fixtures';

describe('markdown from the config', () => {
  it('never renders HTML, scripts or javascript: links', () => {
    const { container } = render(
      <Markdown
        text={[
          '**bold** and [docs](https://docs.corp.example)',
          '',
          '<script>alert(1)</script><img src=x onerror="alert(2)">',
          '',
          '[click](javascript:alert(3)) <b onclick="alert(4)">b</b>',
          '',
          '<iframe src="https://evil.example"></iframe><style>body{}</style>',
        ].join('\n')}
      />,
    );
    expect(container.querySelector('strong')).toHaveTextContent('bold');
    const links = [...container.querySelectorAll('a')];
    expect(links[0]).toHaveAttribute('href', 'https://docs.corp.example');
    expect(links[0]).toHaveAttribute('rel', 'noopener noreferrer');
    expect(
      container.querySelectorAll('script, img, iframe, style, b'),
    ).toHaveLength(0);
    expect(container.innerHTML).not.toContain('javascript:');
    expect(container.innerHTML).not.toContain('onerror');
    expect(container.innerHTML).not.toContain('onclick');
  });
});

describe('search', () => {
  const items = buildSearchItems(fixtures.catalog);

  it('finds ecosystems, domains, links and pages', () => {
    expect(searchItems(items, 'npm').map(i => i.key)).toEqual([
      'ecosystem:npm',
      'domain:registry.npmjs.org',
    ]);
    expect(searchItems(items, 'base64')[0]?.key).toBe('link:cyberchef');
    expect(searchItems(items, 'yarn')[0]?.key).toBe(
      'domain:registry.yarnpkg.com',
    );
    expect(searchItems(items, 'setup')[0]?.key).toBe('page:/setup');
    expect(searchItems(items, 'no such thing')).toEqual([]);
  });

  it('matches every word, in any order', () => {
    expect(searchItems(items, 'registry npm').map(i => i.key)).toContain(
      'domain:registry.npmjs.org',
    );
  });

  it('tells addresses from search terms', () => {
    expect(looksLikeAddress('https://registry.npmjs.org/x')).toBe(true);
    expect(looksLikeAddress('ghcr.io/org/app:1')).toBe(true);
    expect(looksLikeAddress('nginx:1.27')).toBe(true);
    expect(looksLikeAddress('nuget')).toBe(false);
    expect(looksLikeAddress('tools & links')).toBe(false);
  });
});

describe('ecosystem state', () => {
  const [npm, nuget] = fixtures.catalog.ecosystems;

  it('is partly down when some domains do not answer', () => {
    if (!npm) throw new Error('fixture');
    expect(
      summarizeEcosystem(fixtures.catalog, npm, fixtures.status),
    ).toMatchObject({
      state: 'partial',
      detail: "1 of 2 domains don't answer.",
    });
  });

  it('is down when its service is down', () => {
    if (!nuget) throw new Error('fixture');
    expect(
      summarizeEcosystem(fixtures.catalog, nuget, fixtures.status).state,
    ).toBe('down');
  });

  it('is unknown before the first check', () => {
    if (!npm) throw new Error('fixture');
    expect(summarizeEcosystem(fixtures.catalog, npm, undefined).state).toBe(
      'unknown',
    );
  });
});

describe('install steps', () => {
  it('fill in the certificate name and download URL', () => {
    const guides = installGuides({
      fileName: 'corp-root-ca.crt',
      url: 'https://dashi.corp.example/ca/corp-root-ca.crt',
    });
    expect(guides.map(g => g.title)).toEqual([
      'Fedora / RHEL',
      'Debian / Ubuntu',
      'Windows',
      'macOS',
      'Firefox',
      'Node.js',
      'Java',
      'Python',
      'git',
      'Docker / Podman',
    ]);
    const text = JSON.stringify(guides);
    expect(text).toContain(
      'curl -fsSLo corp-root-ca.crt https://dashi.corp.example/ca/corp-root-ca.crt',
    );
    expect(text).toContain('/usr/local/share/ca-certificates/corp-root-ca.crt');
    expect(text).toContain('-alias corp-root-ca -file corp-root-ca.crt');
  });
});

describe('time', () => {
  const now = Date.parse('2026-12-06T12:00:00Z');
  it('reads naturally', () => {
    expect(relativeTime('2026-12-06T11:59:50Z', now)).toBe('just now');
    expect(relativeTime('2026-12-06T11:56:00Z', now)).toBe('4 min ago');
    expect(relativeTime('2026-12-06T09:00:00Z', now)).toBe('3 h ago');
    expect(relativeTime('2026-12-02T12:00:00Z', now)).toBe('4 days ago');
    expect(daysUntil('2027-01-05T12:00:00Z', now)).toBe(30);
  });
});

describe('icon names', () => {
  it('match the list the server validates the config against', () => {
    // If this fails after upgrading @blueprintjs/icons, run `yarn icons`.
    expect(readFileSync(ICON_LIST as string, 'utf8')).toBe(
      (iconNameList as () => string)(),
    );
  });
});
