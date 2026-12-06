import { NonIdealState, type IconName } from '@blueprintjs/core';
import type { ReactNode } from 'react';

interface Props {
  title: string;
  description?: ReactNode;
  icon?: IconName;
  action?: ReactNode;
}

export const EmptyState = ({
  title,
  description,
  icon = 'search',
  action,
}: Props) => (
  <NonIdealState
    className="dashi-empty"
    icon={icon}
    title={title}
    description={description}
    action={action as React.JSX.Element | undefined}
  />
);
