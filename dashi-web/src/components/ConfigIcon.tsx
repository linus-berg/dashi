import { Icon, type IconName } from '@blueprintjs/core';
import type { Icon as IconSpec } from '../api/types';

interface Props {
  icon: IconSpec | null;
  fallback?: IconName;
  size?: number;
  className?: string;
}

/** An icon from the config: a Blueprint icon name or an image Dashi serves. */
export const ConfigIcon = ({
  icon,
  fallback = 'cube',
  size = 20,
  className,
}: Props) => {
  if (icon?.url) {
    return (
      <img
        className={['dashi-icon-image', className].filter(Boolean).join(' ')}
        src={icon.url}
        alt=""
        width={size}
        height={size}
      />
    );
  }
  // Names are checked against the bundled icon set when the config loads.
  const name = (icon?.blueprint ?? fallback) as IconName;
  return <Icon icon={name} size={size} className={className} />;
};
