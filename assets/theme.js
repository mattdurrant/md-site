(() => {
  const key = 'mattdurrant.theme';
  const root = document.documentElement;
  const picker = document.createElement('label');
  picker.className = 'theme-picker';
  picker.innerHTML = `
    <svg aria-hidden="true" width="21" height="21" viewBox="0 0 24 24"
         fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round">
      <g class="sun"><circle cx="12" cy="12" r="4"/>
        <path d="M12 2v2m0 16v2M2 12h2m16 0h2M5 5l1.4 1.4m11.2 11.2L19 19M5 19l1.4-1.4M17.6 6.4 19 5"/>
      </g>
      <path class="moon" d="M20.8 14A9 9 0 0 1 10 3.2 9 9 0 1 0 20.8 14Z"/>
    </svg>
    <select aria-label="Colour theme">
      <option value="system">Use device setting</option>
      <option value="light">Light</option>
      <option value="dark">Dark</option>
    </select>`;
  const select = picker.querySelector('select');
  const system = matchMedia('(prefers-color-scheme: dark)');

  function apply(value) {
    select.value = value === 'dark' || value === 'light' ? value : 'system';
    root.dataset.theme = select.value === 'system' ? (system.matches ? 'dark' : 'light') : select.value;
    picker.title = `Colour theme: ${select.selectedOptions[0].text}`;
  }

  // Run in the head so a saved preference is applied before first paint.
  let saved;
  try { saved = localStorage.getItem(key); } catch { /* Storage may be disabled. */ }
  apply(saved);
  system.addEventListener('change', () => apply(select.value));
  window.addEventListener('storage', event => {
    if (event.key === key || event.key === null) apply(event.newValue);
  });
  select.addEventListener('change', () => {
    apply(select.value);
    try { localStorage.setItem(key, select.value); } catch { /* Keep this page usable. */ }
  });
  // Collapse mobile links before first paint; leave them visible without JS.
  root.classList.add('has-menu');
  document.addEventListener('DOMContentLoaded', () => {
    const nav = document.querySelector('nav');
    if (!nav) return;
    nav.append(picker);
    const menu = nav.querySelector('button[aria-controls="site-links"]');
    if (!menu) return;
    const expanded = () => menu.getAttribute('aria-expanded') === 'true';
    const close = () => menu.setAttribute('aria-expanded', 'false');
    menu.hidden = false;
    menu.addEventListener('click', () => menu.setAttribute('aria-expanded', String(!expanded())));
    nav.addEventListener('keydown', event => {
      if (event.key === 'Escape' && expanded()) {
        close();
        menu.focus();
      }
    });
    document.addEventListener('click', event => {
      if (!nav.contains(event.target) || event.target.closest('a')) close();
    });
    matchMedia('(max-width: 1000px)').addEventListener('change', close);
  });
})();
