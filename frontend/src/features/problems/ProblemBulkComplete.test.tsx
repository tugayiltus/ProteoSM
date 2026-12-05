import { screen, waitFor, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { mockApi } from '../../test/mockApi';
import { PROBLEM, problemRoutes } from '../../test/problemData';
import { renderRoute } from '../../test/renderRoute';

import type { BulkCompletePreview, BulkCompleteResult, ProblemDetail } from './api';

const RESOLUTION = 'Sürücü güncellendi';
const RESOLVED: ProblemDetail = { ...PROBLEM, status: 'resolved', resolution: RESOLUTION };
const BASE = `/api/v1/problems/${PROBLEM.number}`;
const BULK_KEY = `${BASE}/bulk-complete`;
const OPEN_BUTTON = 'Bağlı arızaları tamamla';
const LINKED = [
  { number: 'INC-2026-000010', title: 'Yazıcı 1', status: 'open', teamName: 'Servis Masası', linkedAt: '2026-11-20T09:00:00Z', canOpen: true },
  { number: 'INC-2026-000011', title: 'Yazıcı 2', status: 'on_hold', teamName: 'Servis Masası', linkedAt: '2026-11-20T09:05:00Z', canOpen: true },
];
const PREVIEW: BulkCompletePreview = {
  resolution: RESOLUTION,
  maxTickets: 50,
  tickets: [
    { number: 'INC-2026-000010', subject: 'Yazıcı 1', requesterName: 'Ayşe Kaya', status: 'open', version: 3, isEligible: true, reason: null, openTaskCount: 1 },
    { number: 'INC-2026-000011', subject: 'Yazıcı 2', requesterName: 'Ali Can', status: 'on_hold', version: 4, isEligible: false, reason: 'on_hold', openTaskCount: 0 },
    { number: 'INC-2026-000012', subject: 'Yazıcı 3', requesterName: 'Ece Ak', status: 'in_progress', version: 2, isEligible: true, reason: null, openTaskCount: 0 },
  ],
};

function routes(problem: ProblemDetail = RESOLVED, extra: Record<string, unknown> = {}) {
  return problemRoutes(problem, { [`GET ${BASE}/tickets`]: { status: 200, body: LINKED }, [`GET ${BULK_KEY}`]: { status: 200, body: PREVIEW }, ...extra });
}

describe('Problem bulk complete', () => {
  it('sends the checked eligible incidents with their versions and shows the result', async () => {
    let posted: unknown;
    const result: BulkCompleteResult = {
      completedCount: 0,
      skippedCount: 1,
      tickets: [{ number: 'INC-2026-000010', isCompleted: false, reason: 'changed' }],
    };
    mockApi(
      routes(RESOLVED, {
        [`POST ${BULK_KEY}`]: async (request: Request) => {
          posted = await request.json();
          return { status: 200, body: result };
        },
      }) as never,
    );
    const { user } = renderRoute(`/problems/${PROBLEM.number}`);

    await user.click(await screen.findByRole('button', { name: OPEN_BUTTON }));
    const dialog = await screen.findByRole('dialog');
    expect(await within(dialog).findByText('Ayşe Kaya · 1 açık görev; görev açık kalır')).toBeInTheDocument();
    expect(within(dialog).getByText('Ali Can · Beklemede')).toBeInTheDocument();
    expect(within(dialog).queryByRole('checkbox', { name: 'INC-2026-000011 · Yazıcı 2' })).not.toBeInTheDocument();
    expect(within(dialog).getByLabelText('Çözüm (arıza sahipleri görür)')).toHaveValue(RESOLUTION);

    await user.click(within(dialog).getByRole('checkbox', { name: 'INC-2026-000012 · Yazıcı 3' }));
    await user.click(within(dialog).getByRole('button', { name: '1 arızayı tamamla' }));

    await waitFor(() => expect(posted).toEqual({ resolution: RESOLUTION, tickets: [{ number: 'INC-2026-000010', version: 3 }] }));
    expect(await screen.findByText('Tamamlanan: 0, atlanan: 1.')).toBeInTheDocument();
    expect(screen.getByText('Arıza bu arada değişti; açıp tekrar deneyin')).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'INC-2026-000010' })).toHaveAttribute('href', '/tickets/INC-2026-000010');
  });

  it('blocks an empty resolution', async () => {
    mockApi(routes() as never);
    const { user } = renderRoute(`/problems/${PROBLEM.number}`);

    await user.click(await screen.findByRole('button', { name: OPEN_BUTTON }));
    const dialog = await screen.findByRole('dialog');
    await user.clear(await within(dialog).findByLabelText('Çözüm (arıza sahipleri görür)'));

    expect(within(dialog).getByRole('button', { name: '2 arızayı tamamla' })).toHaveAttribute('aria-disabled', 'true');
  });

  it.each([
    ['a problem that is not resolved', { ...RESOLVED, status: 'known_error' } as ProblemDetail, LINKED],
    ['a viewer outside the owner team', { ...RESOLVED, canWork: false }, LINKED],
    ['only closed incidents', RESOLVED, LINKED.map((item) => ({ ...item, status: 'completed' }))],
  ])('is not offered for %s', async (_case, problem, linked) => {
    mockApi(routes(problem, { [`GET ${BASE}/tickets`]: { status: 200, body: linked } }) as never);
    renderRoute(`/problems/${PROBLEM.number}`);

    expect(await screen.findByRole('list', { name: 'İlgili arızalar' })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: OPEN_BUTTON })).not.toBeInTheDocument();
  });
});
