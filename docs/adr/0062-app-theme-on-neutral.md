# ADR-0062: App Theme on Top of the Neutral Theme

**Date**: 2026-12-05
**Status**: accepted
**Deciders**: Tugay İLTUŞ

## Context

ADR-0027 put the app on the Astryx neutral theme and imported it directly (`@astryxdesign/theme-neutral/built` and
its `theme.css`), without the generated theme module, because that module loaded fonts from Google Fonts at the
time.

The neutral theme draws links in the text color without an underline. Record numbers in lists, linked records on
detail pages and report figures are links, but they looked like plain text. Tugay reported that users did not
know they could open a record from its number and looked for an "Aç" button (2026-12-05 review). The rule in
`frontend/CLAUDE.md` says a change to one kind of part goes through the theme, never through props or CSS on one
page.

## Decision

Built in commit `1ab892b4`, links completed in `951e587e`:

- A ProteoSM theme made with the Astryx theme editor:
  `npx astryx experimental theme editor new proteosm --like neutral`, then one setting,
  `text-decoration: underline` on `link`. Its editor source is `frontend/themes/proteosm/`; the built files are
  `frontend/src/themes/proteosm/`.
- `astryx theme add` writes `frontend/src/astryx-themes.ts` (generated, not edited by hand). `AstryxProvider`
  takes `themes[defaultThemeSlug]` from it; `mount.tsx` no longer imports the neutral `theme.css`.
- The theme fonts are local: the installed `@astryxdesign/theme-neutral/fonts.css` now ships its faces as woff2
  files in the package, so no outside host is called. The reason for the ADR-0027 exception is gone.
- ESLint ignores `themes` and `src/themes`, because the editor rewrites them on every change. The editor preview
  output (`*.preview.html`, PNGs, sheets) is git-ignored.
- `StateLink` (list record numbers that keep the router state) renders the Astryx `Link`, so it gets the same
  underline; the separate "Aç" buttons in lists are removed.

## Alternatives Considered

### Alternative 1: `hasUnderline` on each `Link`
- **Pros**: no theme files, no generated module.
- **Cons**: every link in about 54 files needs the prop, and a new link without it looks like text again.
- **Why not**: the design rules put a change to one kind of part in the theme.

### Alternative 2: A CSS rule on `:root` or in `app.scss`
- **Pros**: one line.
- **Cons**: Astryx forbids palette and part overrides outside the theme; `noLegacyUi.test.ts` checks the styles
  folder; an upgrade can change the link class names.
- **Why not**: breaks the styling rules of ADR-0027.

### Alternative 3: Keep the neutral theme and keep the "Aç" buttons
- **Pros**: no change.
- **Cons**: two ways to open each row, and numbers that look like text; the original complaint stays.
- **Why not**: the review asked for the numbers themselves to open the record.

## Consequences

### Positive
- All links, also future ones, show as links in light and dark mode.
- Later look changes (accent color, spacing, corners) have one place: the theme editor.

### Negative
- About 2,800 lines of generated theme files in the repository, in two folders.
- An Astryx upgrade needs the theme rebuilt with the editor (`npx astryx upgrade`, then `editor show`), not only
  a package bump.

### Risks
- The theme editor is experimental; its file format can change. The editor source in `frontend/themes/` keeps the
  settings, so the theme can be rebuilt.

Related: ADR-0027 (Astryx and color modes).
