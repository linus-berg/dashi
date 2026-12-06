import { InputGroup } from '@blueprintjs/core';
import { useState } from 'react';
import { useLoadedCatalog, useStatus } from '../api/queries';
import { EmptyState } from '../components/EmptyState';
import { LinkTile } from '../components/LinkTile';

export const LinksPage = () => {
  const catalog = useLoadedCatalog();
  const status = useStatus();
  const [filter, setFilter] = useState('');
  const words = filter.toLowerCase().split(/\s+/).filter(Boolean);
  const links = catalog.links.filter(link => {
    const text = [
      link.title,
      link.description ?? '',
      link.category,
      link.url,
      ...link.keywords,
    ]
      .join(' ')
      .toLowerCase();
    return words.every(word => text.includes(word));
  });
  const categories = catalog.categories.filter(c =>
    links.some(l => l.category === c),
  );
  return (
    <div className="dashi-page dashi-links">
      <header className="dashi-page-head dashi-page-head--plain">
        <div>
          <h1>Tools &amp; links</h1>
          <p className="dashi-lead">
            Developer tools and internal systems, all reachable from this
            network.
          </p>
        </div>
      </header>
      <div className="dashi-toolbar">
        <InputGroup
          className="dashi-toolbar__filter"
          leftIcon="filter"
          placeholder="Filter tools and links"
          aria-label="Filter tools and links"
          value={filter}
          onChange={event => {
            setFilter(event.target.value);
          }}
          type="search"
        />
      </div>
      {categories.map(category => (
        <section key={category} className="dashi-category">
          <h2>{category}</h2>
          <div className="dashi-bento dashi-bento--links">
            {links
              .filter(l => l.category === category)
              .map(link => (
                <LinkTile key={link.id} link={link} status={status.data} />
              ))}
          </div>
        </section>
      ))}
      {links.length === 0 && (
        <EmptyState
          title={
            catalog.links.length === 0 ? 'No links yet' : 'Nothing matches'
          }
          description={
            catalog.links.length === 0
              ? 'The config lists no links. Add tools and internal systems under links: and they appear here.'
              : `No tool or link contains "${filter}".`
          }
        />
      )}
    </div>
  );
};
