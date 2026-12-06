import { Callout, Intent } from '@blueprintjs/core';
import type { Catalog } from '../api/types';
import { Markdown } from './Markdown';

const INTENTS = {
  info: Intent.PRIMARY,
  warning: Intent.WARNING,
  danger: Intent.DANGER,
} as const;

const ICONS = {
  info: 'info-sign',
  warning: 'warning-sign',
  danger: 'error',
} as const;

export const NoticeBanner = ({ notice }: { notice: Catalog['notice'] }) => {
  if (!notice) {
    return null;
  }
  return (
    <Callout
      className="dashi-notice"
      intent={INTENTS[notice.level]}
      icon={ICONS[notice.level]}
      role={notice.level === 'info' ? 'status' : 'alert'}
    >
      <Markdown text={notice.text} inline />
    </Callout>
  );
};
