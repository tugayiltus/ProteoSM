import { render } from '@testing-library/react';
import { describe, expect, it } from 'vitest';

import logo from '../../../../docs/brand/logo.svg?raw';
import adminHtml from '../../../admin/index.html?raw';
import indexHtml from '../../../index.html?raw';
import favicon from '../../../public/favicon.svg?raw';
import common from '../i18n/locales/tr/common.json';

import { BrandMark } from './BrandMark';
import { MARK_BUBBLE, MARK_CHECK, MARK_CHECK_WIDTH, MARK_COLORS, MARK_TILE, MARK_VIEW_BOX } from './mark';

describe('brand', () => {
  it('draws the favicon and the logo file from the same shapes as the app mark', () => {
    for (const file of [favicon, logo]) {
      expect(file).toContain(`viewBox="${MARK_VIEW_BOX}"`);
      expect(file).toContain(`width="${MARK_TILE.width}" height="${MARK_TILE.height}" rx="${MARK_TILE.rx}" fill="${MARK_COLORS.tile}"`);
      expect(file).toContain(`d="${MARK_BUBBLE}" fill="${MARK_COLORS.bubble}"`);
      expect(file).toContain(`d="${MARK_CHECK}" stroke="${MARK_COLORS.tile}" stroke-width="${MARK_CHECK_WIDTH}"`);
    }
  });

  it('keeps the brand colors in the app mark on every theme', () => {
    const { container } = render(<BrandMark />);
    expect(container.querySelector('rect')).toHaveAttribute('fill', MARK_COLORS.tile);
    expect(container.querySelector('path')).toHaveAttribute('fill', MARK_COLORS.bubble);
  });

  it('names the product in the title of both entries', () => {
    expect(common.appName).toBe('ProteoSM');
    expect(indexHtml).toContain(`<title>${common.appName}</title>`);
    expect(adminHtml).toContain(`<title>${common.appName} Yönetim</title>`);
  });

  it('links the same icons from both entries', () => {
    for (const icon of ['/favicon.svg', '/favicon-32.png', '/apple-touch-icon.png']) {
      expect(indexHtml).toContain(`href="${icon}"`);
      expect(adminHtml).toContain(`href="${icon}"`);
    }
  });
});
