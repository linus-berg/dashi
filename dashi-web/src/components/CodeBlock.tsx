import { CopyButton } from './CopyButton';

interface Props {
  code: string;
  what?: string;
}

/** A literal snippet with a copy button. */
export const CodeBlock = ({ code, what = 'the command' }: Props) => (
  <div className="dashi-code">
    <pre>
      <code>{code}</code>
    </pre>
    <div className="dashi-code__copy">
      <CopyButton text={code} what={what} />
    </div>
  </div>
);
