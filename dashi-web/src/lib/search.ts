import type { Catalog } from '../api/types';
import type { Icon } from '../api/types';

export type SearchKind = 'page' | 'ecosystem' | 'domain' | 'link';

export interface SearchItem {
  key: string;
  kind: SearchKind;
  title: string;
  detail: string;
  /** In-app route, or null for external links. */
  to: string | null;
  href: string | null;
  icon: Icon | null;
  /** Lower-cased text the query is matched against. */
  text: string;
}

const PAGES: Array<[string, string, string]> = [
  ['Home', '/', 'Ecosystems, links and the address check'],
  ['Domains', '/domains', 'Every public name that works here'],
  ['Tools & links', '/links', 'Developer tools and internal systems'],
  ['Setup', '/setup', 'CA certificates, install steps, check my machine'],
  ['Status', '/status', 'Health of every service, link and domain'],
];

const blueprint = (name: string): Icon => ({ blueprint: name, url: null });

export function buildSearchItems(catalog: Catalog): SearchItem[] {
  const ecosystems = new Map(catalog.ecosystems.map(e => [e.id, e]));
  const items: SearchItem[] = [];
  for (const [title, to, detail] of PAGES) {
    items.push({
      key: `page:${to}`,
      kind: 'page',
      title,
      detail,
      to,
      href: null,
      icon: blueprint('document'),
      text: `${title} ${detail}`.toLowerCase(),
    });
  }
  for (const ecosystem of catalog.ecosystems) {
    items.push({
      key: `ecosystem:${ecosystem.id}`,
      kind: 'ecosystem',
      title: ecosystem.title,
      detail: ecosystem.description ?? ecosystem.category,
      to: `/ecosystems/${ecosystem.id}`,
      href: null,
      icon: ecosystem.icon ?? blueprint('cube'),
      text: [
        ecosystem.id,
        ecosystem.title,
        ecosystem.category,
        ecosystem.description ?? '',
        ...ecosystem.clients,
      ]
        .join(' ')
        .toLowerCase(),
    });
  }
  for (const domain of catalog.domains) {
    const ecosystem = ecosystems.get(domain.ecosystem);
    items.push({
      key: `domain:${domain.id}`,
      kind: 'domain',
      title: domain.id,
      detail: ecosystem ? ecosystem.title : domain.ecosystem,
      to: `/ecosystems/${domain.ecosystem}`,
      href: null,
      icon: blueprint('globe-network'),
      text: `${domain.id} ${domain.note ?? ''}`.toLowerCase(),
    });
  }
  for (const link of catalog.links) {
    items.push({
      key: `link:${link.id}`,
      kind: 'link',
      title: link.title,
      detail: link.description ?? link.category,
      to: null,
      href: link.url,
      icon: link.icon ?? blueprint('link'),
      text: [
        link.title,
        link.category,
        link.description ?? '',
        link.url,
        ...link.keywords,
      ]
        .join(' ')
        .toLowerCase(),
    });
  }
  return items;
}

/** Items containing every word of the query; titles that start with it first. */
export function searchItems(
  items: SearchItem[],
  query: string,
  limit = 12,
): SearchItem[] {
  const words = query.toLowerCase().split(/\s+/).filter(Boolean);
  if (words.length === 0) {
    return items.filter(i => i.kind !== 'domain').slice(0, limit);
  }
  const first = words[0] ?? '';
  return items
    .filter(item => words.every(word => item.text.includes(word)))
    .map(item => {
      const title = item.title.toLowerCase();
      const rank = title.startsWith(first) ? 0 : title.includes(first) ? 1 : 2;
      return { item, rank };
    })
    .sort((a, b) => a.rank - b.rank)
    .slice(0, limit)
    .map(r => r.item);
}

/**
 * Whether the query reads as an address (URL, host, image) rather than a
 * search term: anything with a dot, slash, colon or @ and no spaces.
 */
export const looksLikeAddress = (query: string): boolean => {
  const text = query.trim();
  return text.length > 2 && !/\s/.test(text) && /[./:@]/.test(text);
};
