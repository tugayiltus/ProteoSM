// The proteosm theme. `astryx experimental theme editor` wrote this file once and never changes it again.
// The checked settings live in proteosm.settings.json and the generated proteosm.settings.ts;
// change them with `astryx experimental theme editor set proteosm ...`. Add your own changes below: they win over the settings.
import {defineTheme} from '@astryxdesign/core/theme';
import {proteosmSettings} from './proteosm.settings';

export const proteosmTheme = defineTheme({
  extends: proteosmSettings,
  name: 'proteosm',
  tokens: {
    // Neutral's own value is about 1.5:1 on a white card; a field edge needs 3:1 (WCAG 2.2, 1.4.11).
    '--color-border-control': ['#848484', '#777777'],
  },
});
