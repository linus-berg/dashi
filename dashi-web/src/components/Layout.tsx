import {
  Button,
  KeyComboTag,
  Menu,
  MenuItem,
  PopoverNext,
} from '@blueprintjs/core';
import { useCallback, useEffect, useState } from 'react';
import { Link, NavLink, Outlet, useNavigate } from 'react-router';
import { useLoadedCatalog, useStatus } from '../api/queries';
import { relativeTime } from '../lib/time';
import { useTheme } from '../lib/theme';
import { SearchOmnibar } from './SearchOmnibar';

const NAV: Array<[string, string]> = [
  ['/', 'Home'],
  ['/domains', 'Domains'],
  ['/links', 'Tools & links'],
  ['/setup', 'Setup'],
  ['/status', 'Status'],
];

export const Layout = () => {
  const catalog = useLoadedCatalog();
  const status = useStatus();
  const { isDark, toggleTheme } = useTheme();
  const navigate = useNavigate();
  const [searching, setSearching] = useState(false);
  const open = useCallback(() => {
    setSearching(true);
  }, []);
  const close = useCallback(() => {
    setSearching(false);
  }, []);

  useEffect(() => {
    document.title = catalog.title;
  }, [catalog.title]);

  const invalid = status.data && !status.data.config.valid;
  return (
    <div className="dashi-app">
      <a className="dashi-skip" href="#main">
        Skip to content
      </a>
      <header className="dashi-header">
        <Link className="dashi-brand" to="/">
          <img src="/logo.svg" alt="" width={34} height={34} />
          <span>{catalog.title}</span>
        </Link>
        <nav className="dashi-nav" aria-label="Main">
          {NAV.map(([to, label]) => (
            <NavLink
              key={to}
              to={to}
              end={to === '/'}
              className={({ isActive }) =>
                `dashi-nav__link${isActive ? ' dashi-nav__link--active' : ''}`
              }
            >
              {label}
              {to === '/status' && invalid && (
                <span
                  className="dashi-nav__alert"
                  title="The last config edit has problems"
                >
                  !
                </span>
              )}
            </NavLink>
          ))}
        </nav>
        <div className="dashi-header__tools">
          <Button
            className="dashi-search-trigger"
            icon="search"
            variant="outlined"
            onClick={open}
            aria-label="Search or check an address"
            endIcon={<KeyComboTag combo="mod+k" minimal />}
            text={<span className="dashi-search-trigger__text">Search</span>}
          />
          <Button
            variant="minimal"
            icon={isDark ? 'flash' : 'moon'}
            onClick={toggleTheme}
            aria-label={isDark ? 'Use the light theme' : 'Use the dark theme'}
            title={isDark ? 'Use the light theme' : 'Use the dark theme'}
          />
          <PopoverNext
            className="dashi-nav-menu"
            placement="bottom-end"
            content={
              <Menu aria-label="Main">
                {NAV.map(([to, label]) => (
                  <MenuItem
                    key={to}
                    text={label}
                    onClick={() => {
                      void navigate(to);
                    }}
                  />
                ))}
              </Menu>
            }
          >
            <Button variant="minimal" icon="menu" aria-label="Menu" />
          </PopoverNext>
        </div>
      </header>
      <main id="main" className="dashi-main">
        <Outlet />
      </main>
      <footer className="dashi-footer">
        <span>
          Dashi {catalog.version}. Config revision{' '}
          <code>{catalog.revision}</code>, loaded{' '}
          {relativeTime(catalog.loadedAt)}.
        </span>
        <span>
          Press <kbd>/</kbd> to search.
        </span>
      </footer>
      <SearchOmnibar isOpen={searching} onOpen={open} onClose={close} />
    </div>
  );
};
