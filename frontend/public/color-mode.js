// Applies the stored color mode before the first paint (no light flash in dark mode). Key mirrors COLOR_MODE_STORAGE_KEY.
// A separate file, not an inline script, so the Content-Security-Policy can allow scripts from the site only.
(function () {
  var mode = 'auto';
  try {
    var stored = localStorage.getItem('proteosm-theme');
    if (stored === 'light' || stored === 'dark' || stored === 'auto') mode = stored;
  } catch {
    // Storage is blocked (private mode or policy): keep 'auto'.
  }
  if (mode === 'auto') mode = matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
  document.documentElement.style.colorScheme = mode;
})();
