// The proteosm theme. `astryx experimental theme editor` wrote this file once and never changes it again.
// The checked settings live in proteosm.settings.json and the generated proteosm.settings.ts;
// change them with `astryx experimental theme editor set proteosm ...`. Add your own changes below: they win over the settings.
import {defineTheme} from '@astryxdesign/core/theme';
import {proteosmSettings} from './proteosm.settings';

export const proteosmTheme = defineTheme({
  extends: proteosmSettings,
  name: 'proteosm',
});
