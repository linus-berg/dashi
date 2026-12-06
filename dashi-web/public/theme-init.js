// Mirrors src/lib/theme.tsx: the saved choice, else the system preference.
(function () {
  var dark = false;
  try {
    var saved = localStorage.getItem('dashi.theme');
    dark =
      saved !== null
        ? saved === 'dark'
        : window.matchMedia('(prefers-color-scheme: dark)').matches;
  } catch (e) {
    // Storage disabled: the app decides once it runs.
  }
  // Must match Blueprint's Classes.DARK.
  if (dark) document.body.classList.add('bp6-dark');
  document.documentElement.style.colorScheme = dark ? 'dark' : 'light';
})();
