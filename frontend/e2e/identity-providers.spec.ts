import { expect, test } from '@playwright/test';

import { expectNoHorizontalScroll } from './helpers';
import { adminSession } from './world';

test('admin adds an Active Directory provider; it stays closed until tested and login stays local', async ({ browser }) => {
  const admin = await adminSession(browser);
  const page = admin.page;

  await page.goto('/admin/identity-providers');
  await expect(page.getByText('Yerel yönetici girişi')).toBeVisible();
  await expectNoHorizontalScroll(page);
  await page.getByRole('button', { name: 'Sağlayıcı ekle' }).click();

  const settings = page.getByRole('region', { name: 'Bağlantı ayarları' });
  await settings.getByLabel(/^Görünen ad/).fill('Merkez dizini');
  await settings.getByLabel(/^Sunucu 1/).fill('dc1.sirket.local');
  await settings.getByLabel(/^Arama kökü/).fill('DC=sirket,DC=local');
  await settings.getByLabel(/^Servis hesabı DN/).fill('CN=svc,DC=sirket,DC=local');
  await settings.getByLabel(/^Servis hesabı şifresi/).fill('svc-şifre');
  await settings.getByRole('button', { name: 'Oluştur' }).click();

  await expect(page.getByRole('heading', { level: 1, name: 'Merkez dizini' })).toBeVisible();
  await expect(settings.getByText('Kayıtlı. Değiştirmek için yeni değeri yazın.')).toBeVisible();
  await expect(settings.getByLabel(/^Servis hesabı şifresi/)).toHaveValue('');
  const state = page.getByRole('region', { name: 'Durum' });
  await expect(state.getByRole('button', { name: 'Aç', exact: true })).toHaveAttribute('aria-disabled', 'true');
  await expectNoHorizontalScroll(page);

  const domains = page.getByRole('region', { name: 'E-posta alan adları' });
  await domains.getByLabel('Alan adı', { exact: true }).fill('dizin.example');
  await domains.getByRole('button', { name: 'Ekle' }).click();
  // The button is also disabled while the request runs, so only the answer proves the save.
  const saved = page.waitForResponse((response) => response.request().method() === 'PUT' && response.url().endsWith('/domains'));
  await domains.getByRole('button', { name: 'Alan adlarını kaydet' }).click();
  expect((await saved).status()).toBe(200);
  await page.reload();
  await expect(domains.getByText('dizin.example', { exact: true })).toBeVisible();

  const visitor = await browser.newContext();
  const login = await visitor.newPage();
  await login.goto('/login');
  await expect(login.getByLabel('E-posta', { exact: true })).toBeVisible();
  await expect(login.getByRole('button', { name: 'Devam' })).toHaveCount(0);
  await visitor.close();

  // The provider list is shared by the run: leave it as it was found.
  await state.getByRole('button', { name: 'Sağlayıcıyı kaldır' }).click();
  await page.getByRole('dialog').getByRole('button', { name: 'Kaldır', exact: true }).click();
  await expect(page).toHaveURL(/\/admin\/identity-providers$/);
  await expect(page.getByText('Merkez dizini')).toHaveCount(0);
});
