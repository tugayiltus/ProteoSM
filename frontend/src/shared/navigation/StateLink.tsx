/**
 * @input A destination, the router state to carry, a ref, and the link text.
 * @output An Astryx link that keeps the router state.
 * @position Rows and cards that open a record and must lead back to their list (breadcrumb return).
 */
import { Link } from '@astryxdesign/core/Link';
import type { MouseEvent, ReactNode, Ref } from 'react';
import { useNavigate } from 'react-router';

import type { linkState } from './returnTo';

export interface StateLinkProps {
  href: string;
  state: ReturnType<typeof linkState>;
  children: ReactNode;
  /** Accessible name when the visible text is not enough, e.g. "Aç INC-2026-000001". */
  label?: string;
  ref?: Ref<HTMLAnchorElement>;
}

const PRIMARY_BUTTON = 0;

/** A modified or non-primary click opens a new tab or window, so the browser must handle it. */
const opensElsewhere = (event: MouseEvent) => event.button !== PRIMARY_BUTTON || event.metaKey || event.ctrlKey || event.shiftKey || event.altKey;

/**
 * Astryx links take no router state, so a plain click navigates here with the state.
 * The Astryx `Link` keeps the theme's link look (ADR-0027).
 */
export function StateLink({ href, state, children, label, ref }: StateLinkProps) {
  const navigate = useNavigate();
  return (
    <Link
      href={href}
      label={label}
      ref={ref}
      type="inherit"
      onClick={(event) => {
        if (event.defaultPrevented || opensElsewhere(event)) {
          return;
        }
        event.preventDefault();
        void navigate(href, { state });
      }}
    >
      {children}
    </Link>
  );
}
