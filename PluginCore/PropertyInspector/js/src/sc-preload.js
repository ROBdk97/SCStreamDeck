//// ****************************************************************
// * SC PI Preload
// * Holds the first paint until the plugin confirms the theme.
//// ****************************************************************

(function () {
  const root = document.documentElement;
  if (root) root.style.visibility = 'hidden';
  let revealed = false;
  const reveal = () => {
    if (revealed) return;
    revealed = true;
    if (root) root.style.visibility = '';
  };
  globalThis.SCPIRevealTheme = reveal;
  setTimeout(reveal, 2000);

  const link = document.getElementById('pi-theme-styles');
  if (!link) return;
  let file = 'default.css';
  try {
    const cached = localStorage.getItem('scsd.selectedTheme');
    if (typeof cached === 'string' && /^[a-z0-9_-]+\.css$/i.test(cached)) file = cached;
  } catch (_) {
    // The plugin will supply the selected theme.
  }
  link.href = `../css/themes/${file}`;
})();
