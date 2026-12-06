import { Button, type ButtonProps } from '@blueprintjs/core';
import { copyText } from '../lib/clipboard';
import { useToast } from '../lib/toaster';

interface Props {
  text: string;
  /** What is copied, for the label and the confirmation ("the domains"). */
  what: string;
  label?: string;
  size?: ButtonProps['size'];
  variant?: ButtonProps['variant'];
}

export const CopyButton = ({
  text,
  what,
  label,
  size = 'small',
  variant = 'minimal',
}: Props) => {
  const toast = useToast();
  const copy = async () => {
    if (await copyText(text)) {
      toast.show(`Copied ${what}`, 'success');
    } else {
      toast.show(
        `Couldn't copy ${what}: select the text and press Ctrl+C`,
        'warning',
      );
    }
  };
  return (
    <Button
      icon="duplicate"
      size={size}
      variant={variant}
      aria-label={`Copy ${what}`}
      title={`Copy ${what}`}
      text={label}
      onClick={copy}
    />
  );
};
