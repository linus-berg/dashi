// Writes the names of all Blueprint icons, one per line, to the file the
// server uses to validate `icon:` fields in the config. Run it (yarn icons)
// after upgrading @blueprintjs/icons; a unit test fails until you do.
import { writeFileSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { IconNames } from '@blueprintjs/icons';

export const ICON_LIST = resolve(
  dirname(fileURLToPath(import.meta.url)),
  '../../Dashi.Api/Catalog/BlueprintIcons.txt',
);

export const iconNameList = () =>
  [...new Set(Object.values(IconNames))].sort().join('\n') + '\n';

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  writeFileSync(ICON_LIST, iconNameList());
  console.log(`Wrote ${ICON_LIST}`);
}
