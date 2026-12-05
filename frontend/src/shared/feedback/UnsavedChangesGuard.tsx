/**
 * @input `when`: true, false, or a function that decides per navigation; with a function, `isDirty` says whether the form changed.
 * @output A leave confirmation while a navigation is blocked; nothing otherwise.
 * @position Inside a form page that has unsaved changes.
 */
import { useEffect } from 'react';
import { useTranslation } from 'react-i18next';
import { useBlocker, type BlockerFunction } from 'react-router';

import { ConfirmDialog } from './ConfirmDialog';

/** A fixed answer, or a per-navigation rule plus the changed state that the tab-close prompt needs. */
type UnsavedChangesGuardProps = { when: boolean } | { when: BlockerFunction; isDirty: boolean };

/**
 * While `when` holds, in-app navigation asks for confirmation and closing or reloading the tab triggers
 * the browser's own leave prompt. A function decides per navigation (e.g. "not when opening the record just created").
 * The browser prompt has no next location, so with a function it follows `isDirty`.
 */
export function UnsavedChangesGuard(props: UnsavedChangesGuardProps) {
  const { t } = useTranslation();
  const blocker = useBlocker(props.when);
  const asksOnUnload = typeof props.when === 'function' ? 'isDirty' in props && props.isDirty : props.when;

  // Synchronizes with the browser's own leave prompt (tab close, reload).
  useEffect(() => {
    if (!asksOnUnload) {
      return undefined;
    }
    const onBeforeUnload = (event: BeforeUnloadEvent) => event.preventDefault();
    window.addEventListener('beforeunload', onBeforeUnload);
    return () => window.removeEventListener('beforeunload', onBeforeUnload);
  }, [asksOnUnload]);

  if (blocker.state !== 'blocked') {
    return null;
  }
  return (
    <ConfirmDialog
      title={t('unsaved.title')}
      message={t('unsaved.message')}
      confirmLabel={t('unsaved.leave')}
      variant="danger"
      isPending={false}
      error={null}
      onConfirm={() => blocker.proceed()}
      onCancel={() => blocker.reset()}
    />
  );
}
