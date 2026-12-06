import { Button, Callout, InputGroup, Spinner } from '@blueprintjs/core';
import { useState, type SubmitEvent } from 'react';
import { useSearchParams } from 'react-router';
import { useLoadedCatalog, useResolution, useStatus } from '../api/queries';
import { RouteSlip } from './RouteSlip';

/** A few addresses from the config itself, to show what can be pasted. */
function examples(catalog: ReturnType<typeof useLoadedCatalog>): string[] {
  const picks: string[] = [];
  const seen = new Set<string>();
  for (const domain of catalog.domains) {
    if (domain.wildcard || seen.has(domain.ecosystem)) {
      continue;
    }
    seen.add(domain.ecosystem);
    if (/^(registry-1\.|index\.)?docker\.io$/.test(domain.host)) {
      picks.push('nginx:1.27');
    } else {
      picks.push(`https://${domain.id}/`);
    }
    if (picks.length === 3) {
      break;
    }
  }
  return picks;
}

/** "Does it work here?": paste an address, see which service answers it. */
export const Resolver = () => {
  const catalog = useLoadedCatalog();
  const status = useStatus();
  const [params, setParams] = useSearchParams();
  const submitted = params.get('q') ?? '';
  const [text, setText] = useState(submitted);
  const resolution = useResolution(submitted);

  const check = (query: string) => {
    setText(query);
    setParams(query.trim() ? { q: query.trim() } : {}, { replace: true });
  };
  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault();
    check(text);
  };

  return (
    <section className="dashi-resolver" aria-labelledby="resolver-title">
      <h1 id="resolver-title" className="dashi-hero-title">
        Does it work here?
      </h1>
      <p className="dashi-hero-lead">
        Paste a package URL, a container image or a host name to see which
        internal service answers it.
      </p>
      <form className="dashi-resolver__form" onSubmit={submit} role="search">
        <InputGroup
          className="dashi-resolver__input"
          size="large"
          leftIcon="search"
          placeholder="https://registry.npmjs.org/express, nginx:1.27, github.com/org/repo"
          aria-label="Address to check"
          value={text}
          onChange={event => {
            setText(event.target.value);
          }}
          spellCheck={false}
          autoComplete="off"
        />
        <Button
          type="submit"
          size="large"
          intent="primary"
          text="Check"
          disabled={text.trim().length === 0}
        />
      </form>
      <div className="dashi-resolver__examples">
        <span>Try</span>
        {examples(catalog).map(example => (
          <Button
            key={example}
            variant="minimal"
            size="small"
            className="dashi-chip"
            text={example}
            onClick={() => {
              check(example);
            }}
          />
        ))}
      </div>
      <div className="dashi-resolver__result">
        {resolution.isFetching && !resolution.data && <Spinner size={20} />}
        {resolution.error && (
          <Callout intent="warning" icon="help" compact>
            {resolution.error.message}
          </Callout>
        )}
        {resolution.data && !resolution.error && (
          <RouteSlip
            key={resolution.data.query}
            resolution={resolution.data}
            catalog={catalog}
            status={status.data}
          />
        )}
      </div>
    </section>
  );
};
