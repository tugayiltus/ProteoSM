/**
 * @output The mark as an icon in its own brand colors, so light and dark themes need no second file.
 * @position `Icons.brand`; render it through `Icon`.
 */
import { createLucideIcon } from 'lucide-react';

import { MARK_BUBBLE, MARK_CHECK, MARK_CHECK_WIDTH, MARK_COLORS, MARK_TILE } from './mark';

export const BrandMark = createLucideIcon('proteosm', [
  ['rect', { ...MARK_TILE, fill: MARK_COLORS.tile, stroke: 'none', key: 'tile' }],
  ['path', { d: MARK_BUBBLE, fill: MARK_COLORS.bubble, stroke: 'none', key: 'bubble' }],
  ['path', { d: MARK_CHECK, stroke: MARK_COLORS.tile, strokeWidth: MARK_CHECK_WIDTH, key: 'check' }],
]);
