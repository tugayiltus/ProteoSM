/** Turkish text helpers (ADR-0006). */
export const TURKISH_LOCALE = 'tr-TR';

export const trUpper = (value: string): string => value.toLocaleUpperCase(TURKISH_LOCALE);
export const trLower = (value: string): string => value.toLocaleLowerCase(TURKISH_LOCALE);

/** Same key as the server's `TurkishText.ToSearchKey`: trimmed, Turkish lower case, dotless ı folded to i. */
export const toSearchKey = (value: string): string => trLower(value.trim()).replaceAll('ı', 'i');
