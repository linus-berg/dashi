import { MenuItem, useHotkeys } from '@blueprintjs/core';
import { Omnibar, type ItemRenderer } from '@blueprintjs/select';
import { useMemo, useState } from 'react';
import { useNavigate } from 'react-router';
import { useLoadedCatalog, useResolution, useStatus } from '../api/queries';
import type { Resolution } from '../api/types';
import {
  buildSearchItems,
  looksLikeAddress,
  searchItems,
  type SearchItem,
} from '../lib/search';
import { useDebounced } from '../lib/useDebounced';
import { ConfigIcon } from './ConfigIcon';
import { RouteSlip } from './RouteSlip';

type OmniItem =
  | { type: 'resolve'; resolution: Resolution }
  | { type: 'item'; item: SearchItem };

const KIND_LABELS: Record<SearchItem['kind'], string> = {
  page: 'Page',
  ecosystem: 'Ecosystem',
  domain: 'Domain',
  link: 'Link',
};

const keyOf = (item: OmniItem) =>
  item.type === 'resolve' ? 'resolve' : item.item.key;

interface Props {
  isOpen: boolean;
  onOpen: () => void;
  onClose: () => void;
}

/**
 * Ctrl/Cmd+K or "/": searches ecosystems, domains, links and pages, and
 * answers pasted addresses directly.
 */
export const SearchOmnibar = ({ isOpen, onOpen, onClose }: Props) => {
  const catalog = useLoadedCatalog();
  const status = useStatus();
  const navigate = useNavigate();
  const [query, setQuery] = useState('');
  const debounced = useDebounced(query.trim(), 200);
  const resolution = useResolution(isOpen ? debounced : '');
  const all = useMemo(() => buildSearchItems(catalog), [catalog]);

  const hotkeys = useMemo(
    () => [
      {
        combo: 'mod+k',
        global: true,
        label: 'Search or check an address',
        allowInInput: true,
        preventDefault: true,
        onKeyDown: onOpen,
      },
      {
        combo: '/',
        global: true,
        label: 'Search or check an address',
        preventDefault: true,
        onKeyDown: onOpen,
      },
    ],
    [onOpen],
  );
  useHotkeys(hotkeys);

  const items = useMemo<OmniItem[]>(() => {
    const found: OmniItem[] = searchItems(all, query).map(item => ({
      type: 'item',
      item,
    }));
    const answer = resolution.data;
    if (answer && answer.query === debounced && debounced === query.trim()) {
      const resolved: OmniItem = { type: 'resolve', resolution: answer };
      // An address goes first; a plain word ("nginx") may be an image too.
      return looksLikeAddress(query)
        ? [resolved, ...found]
        : [...found, resolved];
    }
    return found;
  }, [all, query, debounced, resolution.data]);

  const select = (selected: OmniItem) => {
    onClose();
    setQuery('');
    if (selected.type === 'resolve') {
      const answer = selected.resolution;
      if (answer.mirrored && answer.ecosystem) {
        void navigate(`/ecosystems/${answer.ecosystem}`);
      } else {
        void navigate(`/?q=${encodeURIComponent(answer.query)}`);
      }
      return;
    }
    const { item } = selected;
    if (item.to) {
      void navigate(item.to);
    } else if (item.href) {
      window.open(item.href, '_blank', 'noopener,noreferrer');
    }
  };

  const render: ItemRenderer<OmniItem> = (
    item,
    { handleClick, handleFocus, modifiers, ref },
  ) => {
    if (item.type === 'resolve') {
      return (
        <li key="resolve" ref={ref}>
          <button
            type="button"
            className={`dashi-omni-resolve${modifiers.active ? ' dashi-omni-resolve--active' : ''}`}
            onClick={handleClick}
            onFocus={handleFocus}
          >
            <RouteSlip
              resolution={item.resolution}
              catalog={catalog}
              status={status.data}
              compact
            />
          </button>
        </li>
      );
    }
    const entry = item.item;
    return (
      <MenuItem
        key={entry.key}
        ref={ref}
        active={modifiers.active}
        icon={<ConfigIcon icon={entry.icon} size={16} />}
        text={
          <span className="dashi-omni-item">
            <span
              className={entry.kind === 'domain' ? 'dashi-mono' : undefined}
            >
              {entry.title}
            </span>
            <span className="dashi-omni-item__detail">{entry.detail}</span>
          </span>
        }
        label={KIND_LABELS[entry.kind]}
        onClick={handleClick}
        onFocus={handleFocus}
        roleStructure="listoption"
      />
    );
  };

  return (
    <Omnibar<OmniItem>
      isOpen={isOpen}
      onClose={() => {
        onClose();
        setQuery('');
      }}
      items={items}
      itemRenderer={render}
      itemListPredicate={(_query, list) => list}
      itemsEqual={(a, b) => keyOf(a) === keyOf(b)}
      query={query}
      onQueryChange={setQuery}
      onItemSelect={select}
      resetOnSelect
      inputProps={{
        placeholder: 'Search, or paste a URL, image or host',
        'aria-label': 'Search or check an address',
      }}
      noResults={
        <MenuItem
          disabled
          text={
            resolution.isFetching
              ? 'Checking…'
              : 'Nothing on the menu matches that.'
          }
          roleStructure="listoption"
        />
      }
      className="dashi-omnibar"
    />
  );
};
