/**
 * Copies text. The Clipboard API needs a secure context (https or
 * localhost); Dashi is often reached over plain http inside the network, so
 * fall back to a hidden textarea and execCommand.
 */
export async function copyText(text: string): Promise<boolean> {
  if (window.isSecureContext && 'clipboard' in navigator) {
    try {
      await navigator.clipboard.writeText(text);
      return true;
    } catch {
      // Permission denied: try the fallback.
    }
  }
  const area = document.createElement('textarea');
  area.value = text;
  area.setAttribute('readonly', '');
  area.className = 'dashi-offscreen';
  document.body.appendChild(area);
  area.select();
  let copied: boolean;
  try {
    // Deprecated, but the only option outside secure contexts.
    // eslint-disable-next-line @typescript-eslint/no-deprecated
    copied = document.execCommand('copy');
  } catch {
    copied = false;
  }
  area.remove();
  return copied;
}
