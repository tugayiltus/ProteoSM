import { screen, waitFor, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { CHANGE_TEMPLATE } from '../../../test/changeData';
import { ADMIN_ME, mockApi } from '../../../test/mockApi';
import { renderRoute } from '../../../test/renderRoute';
import { chooseOption } from '../../../test/select';
import { TEAMS } from '../../../test/taskData';

const PATH = '/api/v1/admin/change-templates';

function routes(extra: Record<string, unknown> = {}) {
  return {
    'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
    [`GET ${PATH}`]: { status: 200, body: [CHANGE_TEMPLATE, { ...CHANGE_TEMPLATE, id: 'tpl-2', name: 'Eski şablon', isActive: false }] },
    'GET /api/v1/reference/teams': { status: 200, body: TEAMS },
    'GET /api/v1/services': { status: 200, body: { items: [], page: 1, pageSize: 200, totalCount: 0 } },
    ...extra,
  } as never;
}

describe('ChangeTemplatesPage', () => {
  it('lists the templates with team, task count, revision and state', async () => {
    mockApi(routes());
    renderRoute('/admin/change-templates');

    const table = await screen.findByRole('table');
    expect(within(table).getByText('Sunucu yaması')).toBeInTheDocument();
    expect(within(table).getAllByText('Saha Destek')).toHaveLength(2);
    expect(within(table).getByText('Pasif')).toBeInTheDocument();
  });

  it('creates a template with its phase tasks', async () => {
    let posted: unknown;
    mockApi(
      routes({
        [`POST ${PATH}`]: async (request: Request) => {
          posted = await request.json();
          return { status: 201, body: CHANGE_TEMPLATE };
        },
      }),
    );
    const { user } = renderRoute('/admin/change-templates');

    await user.click(await screen.findByRole('button', { name: 'Yeni şablon' }));
    const dialog = await screen.findByRole('dialog', { name: 'Yeni şablon' });
    expect(within(dialog).queryByRole('switch', { name: 'Aktif' })).not.toBeInTheDocument();
    await user.type(within(dialog).getByRole('textbox', { name: /^Ad/ }), 'Yazıcı değişimi');
    await chooseOption(user, 'Sorumlu ekip', 'Saha Destek', dialog);
    await user.click(within(dialog).getByRole('button', { name: 'Görev ekle' }));
    await chooseOption(user, 'Aşama', 'Hazırlık', dialog);
    await user.type(within(dialog).getByLabelText('Görev 1'), 'Toner sipariş et');
    await user.click(within(dialog).getByRole('button', { name: 'Oluştur' }));

    await waitFor(() =>
      expect(posted).toMatchObject({
        name: 'Yazıcı değişimi',
        ownerTeamId: 'team-2',
        risk: 'medium',
        serviceId: null,
        tasks: [{ phase: 'preparation', title: 'Toner sipariş et' }],
      }),
    );
  });

  it('deactivates a template with the version it was read at', async () => {
    let put: unknown;
    mockApi(
      routes({
        [`PUT ${PATH}/${CHANGE_TEMPLATE.id}`]: async (request: Request) => {
          put = await request.json();
          return { status: 200, body: { ...CHANGE_TEMPLATE, isActive: false } };
        },
      }),
    );
    const { user } = renderRoute('/admin/change-templates');

    await user.click(await screen.findByRole('button', { name: 'Düzenle Sunucu yaması' }));
    const dialog = await screen.findByRole('dialog', { name: 'Şablonu düzenle' });
    await user.click(within(dialog).getByRole('switch', { name: 'Aktif' }));
    await user.click(within(dialog).getByRole('button', { name: 'Kaydet' }));

    await waitFor(() =>
      expect(put).toMatchObject({ version: CHANGE_TEMPLATE.version, isActive: false, draft: { name: 'Sunucu yaması', tasks: [{ phase: 'preparation', title: 'Anlık görüntü al' }] } }),
    );
  });
});
