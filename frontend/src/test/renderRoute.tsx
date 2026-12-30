import { LayerProvider } from '@astryxdesign/core/Layer';
import { QueryClientProvider } from '@tanstack/react-query';
import { render } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { createMemoryRouter, RouterProvider, type InitialEntry } from 'react-router';

import { createQueryClient } from '../app/queryClient';
import { resetCsrfToken } from '../shared/api/client';
import { AstryxProvider } from '../shared/ui/AstryxProvider';

import { allRoutes } from './allRoutes';

export function renderRoute(path: InitialEntry) {
  resetCsrfToken();
  const queryClient = createQueryClient({ retry: false });
  const router = createMemoryRouter(allRoutes, { initialEntries: [path] });
  const user = userEvent.setup();
  render(
    <QueryClientProvider client={queryClient}>
      <AstryxProvider>
        {/* Keeps toasts in this tree, so the cleanup after each test unmounts them. */}
        <LayerProvider>
          <RouterProvider router={router} />
        </LayerProvider>
      </AstryxProvider>
    </QueryClientProvider>,
  );
  return { router, user, queryClient };
}
