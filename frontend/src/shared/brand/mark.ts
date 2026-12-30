/**
 * @output The ProteoSM mark: a speech bubble with a check on a green tile (a request came in and is solved).
 * @position One source for the app icon; `public/favicon.svg` and `docs/brand/logo.svg` repeat the shapes and a test keeps them equal.
 */
export const MARK_VIEW_BOX = '0 0 24 24';
export const MARK_TILE = { width: 24, height: 24, rx: 5.6 } as const;
export const MARK_BUBBLE =
  'M7.1 4.9h9.8a3.4 3.4 0 0 1 3.4 3.4v5.6a3.4 3.4 0 0 1-3.4 3.4H12l-4.5 3.3v-3.3h-.4a3.4 3.4 0 0 1-3.4-3.4V8.3a3.4 3.4 0 0 1 3.4-3.4z';
export const MARK_CHECK = 'M8.4 11.25l2.65 2.65 4.7-5.1';
export const MARK_CHECK_WIDTH = 2.25;
/** Fixed brand colors, not theme tokens: the tile carries its own background, so the mark is the same on every theme. */
export const MARK_COLORS = { tile: '#0F766E', bubble: '#FFFFFF' } as const;
