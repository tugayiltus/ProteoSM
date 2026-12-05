import { describe, expect, it } from 'vitest';

import { trLower, trUpper } from './turkish';

describe('trUpper / trLower', () => {
  it('uses Turkish dotted and dotless i', () => {
    expect(trUpper('istanbul ılık')).toBe('İSTANBUL ILIK');
    expect(trLower('IŞIK İLKER')).toBe('ışık ilker');
  });
});
