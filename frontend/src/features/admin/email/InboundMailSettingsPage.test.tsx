import { screen, waitFor, within } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import { ADMIN_ME, mockApi } from '../../../test/mockApi';
import { renderRoute } from '../../../test/renderRoute';

import type { InboundMailSettings } from './inboundSettingsApi';

const PATH = '/api/v1/admin/inbound-mail-settings';
const PAGE = '/admin/inbound-mail';

const SETTINGS: InboundMailSettings = {
  host: 'imap.sirket.com',
  port: 993,
  security: 'ssl_tls',
  userName: 'destek@sirket.com',
  hasPassword: true,
  folder: 'INBOX',
  isTested: false,
  isEnabled: false,
  lastTestedAt: null,
  lastTestSucceeded: null,
  lastTestErrorCode: null,
  version: 2,
};

function setup(settings: InboundMailSettings, extra: Record<string, unknown> = {}) {
  return mockApi({
    'GET /api/v1/auth/me': { status: 200, body: ADMIN_ME },
    [`GET ${PATH}`]: { status: 200, body: settings },
    ...extra,
  } as never);
}

const bodyOf = async (calls: Request[], method: string, url: string) => {
  const call = calls.find((c) => c.method === method && c.url.endsWith(url));
  return call ? ((await call.clone().json()) as Record<string, unknown>) : undefined;
};

describe('InboundMailSettingsPage', () => {
  it('keeps the reader off until a test passes and offers no plain-text connection', async () => {
    setup(SETTINGS);
    renderRoute(PAGE);

    const enable = await screen.findByRole('button', { name: 'Okumayı aç' });
    expect(enable).toHaveAttribute('aria-disabled', 'true');
    expect(screen.getByRole('radio', { name: 'SSL/TLS (genelde 993)' })).toBeChecked();
    expect(screen.queryByRole('radio', { name: /Yok/ })).not.toBeInTheDocument();
  });

  it('saves without the password when the field stays empty and switches the port with the security', async () => {
    const api = setup(SETTINGS, { [`PUT ${PATH}`]: { status: 200, body: { ...SETTINGS, port: 143, security: 'start_tls', version: 3 } } });
    const { user } = renderRoute(PAGE);

    await user.click(await screen.findByRole('radio', { name: 'STARTTLS (genelde 143)' }));
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(async () =>
      expect(await bodyOf(api.calls, 'PUT', PATH)).toEqual({
        host: 'imap.sirket.com',
        port: 143,
        security: 'start_tls',
        userName: 'destek@sirket.com',
        password: null,
        folder: 'INBOX',
        version: 2,
      }),
    );
  });

  it('empties the password and allows a test after a save with a new password', async () => {
    setup(SETTINGS, { [`PUT ${PATH}`]: { status: 200, body: { ...SETTINGS, version: 3 } } });
    const { user } = renderRoute(PAGE);

    await user.type(await screen.findByLabelText(/^Şifre/), 'yeni-sifre-2026');
    await user.click(screen.getByRole('button', { name: 'Kaydet' }));

    await waitFor(() => expect(screen.getByLabelText(/^Şifre/)).toHaveValue(''));
    expect(screen.getByRole('button', { name: 'Bağlantıyı dene' })).not.toHaveAttribute('aria-disabled', 'true');
  });

  it('asks before it stops the reader', async () => {
    const running = { ...SETTINGS, isTested: true, isEnabled: true };
    const api = setup(running, { [`POST ${PATH}/disable`]: { status: 200, body: { ...running, isEnabled: false, version: 3 } } });
    const { user } = renderRoute(PAGE);

    await user.click(await screen.findByRole('button', { name: 'Okumayı kapat' }));
    const dialog = await screen.findByRole('dialog');
    await user.click(within(dialog).getByRole('button', { name: 'Onayla' }));

    await waitFor(async () => expect(await bodyOf(api.calls, 'POST', `${PATH}/disable`)).toEqual({ version: 2 }));
  });
});
