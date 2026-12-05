import { render } from '@testing-library/react';
import { createMemoryRouter, RouterProvider } from 'react-router';
import { describe, expect, it } from 'vitest';

import '../i18n';

import { UnsavedChangesGuard } from './UnsavedChangesGuard';

type GuardProps = Parameters<typeof UnsavedChangesGuard>[0];

function renderGuard(props: GuardProps) {
  const router = createMemoryRouter([{ path: '/', element: <UnsavedChangesGuard {...props} /> }]);
  render(<RouterProvider router={router} />);
}

/** Fires the event the browser sends on tab close or reload; a prevented default means the browser asks first. */
function unloadIsBlocked(): boolean {
  const event = new Event('beforeunload', { cancelable: true });
  window.dispatchEvent(event);
  return event.defaultPrevented;
}

const blockAll = () => true;

describe('UnsavedChangesGuard', () => {
  it.each([
    ['a clean form', { when: false }, false],
    ['a changed form', { when: true }, true],
    ['a clean form with a per-navigation rule', { when: blockAll, isDirty: false }, false],
    ['a changed form with a per-navigation rule', { when: blockAll, isDirty: true }, true],
  ] as const)('asks before the tab closes only for %s', (_name, props, blocked) => {
    renderGuard(props);
    expect(unloadIsBlocked()).toBe(blocked);
  });
});
