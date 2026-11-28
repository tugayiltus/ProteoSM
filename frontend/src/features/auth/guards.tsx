import type { PropsWithChildren } from 'react';
import { Navigate, useLocation } from 'react-router';

import { ErrorState, LoadingState } from '../../shared/feedback/States';
import { ROUTES } from '../../shared/routes';
import { ForbiddenPage } from '../../shared/ui/ForbiddenPage';

import { useMe, type Role } from './api';
import { SessionContext, useSession } from './session';

export function RequireSession({ children }: PropsWithChildren) {
  const me = useMe();
  const location = useLocation();

  if (me.isPending) {
    return <LoadingState />;
  }
  if (me.isError) {
    return <ErrorState error={me.error} onRetry={() => void me.refetch()} />;
  }
  if (me.data === null) {
    return <Navigate to={ROUTES.login} replace state={{ from: `${location.pathname}${location.search}` }} />;
  }
  if (me.data.mustChangePassword && location.pathname !== ROUTES.changePassword) {
    return <Navigate to={ROUTES.changePassword} replace />;
  }
  return <SessionContext value={me.data}>{children}</SessionContext>;
}

/**
 * Other roles see the 403 page, so a typed or shared URL never lands silently on another page.
 * `handOver` sends them home instead: the admin entry passes other roles to the user application (ADR-0038).
 */
export function RequireRole({ roles, handOver = false, children }: PropsWithChildren<{ roles: readonly Role[]; handOver?: boolean }>) {
  const me = useSession();
  if (!roles.includes(me.role)) {
    return handOver ? <Navigate to={ROUTES.home} replace /> : <ForbiddenPage />;
  }
  return children;
}
