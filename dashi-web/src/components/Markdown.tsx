import ReactMarkdown, { type Components } from 'react-markdown';
import rehypeSanitize from 'rehype-sanitize';
import remarkGfm from 'remark-gfm';

const COMPONENTS: Components = {
  a: ({ href, children }) => (
    <a href={href} target="_blank" rel="noopener noreferrer">
      {children}
    </a>
  ),
};

const INLINE_COMPONENTS: Components = {
  ...COMPONENTS,
  p: ({ children }) => <>{children}</>,
};

interface Props {
  text: string;
  /** Render a single paragraph without the <p> (for notices and list items). */
  inline?: boolean;
}

/**
 * Markdown from the config. Raw HTML is never rendered (react-markdown drops
 * it without rehype-raw) and the result is sanitised as well, so a config
 * can't put scripts, styles or javascript: links on the page.
 */
export const Markdown = ({ text, inline }: Props) => (
  <ReactMarkdown
    remarkPlugins={[remarkGfm]}
    rehypePlugins={[rehypeSanitize]}
    skipHtml
    components={inline ? INLINE_COMPONENTS : COMPONENTS}
  >
    {text}
  </ReactMarkdown>
);
