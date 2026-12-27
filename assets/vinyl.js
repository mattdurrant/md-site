(() => {
  const search = document.querySelector('input[type=search]');
  if (!search) return;
  const output = document.querySelector('output');
  const form = search.form;
  const list = document.querySelector('.listings, .wanted');
  const rows = Array.from(list.children, (node, index) => {
    const time = node.querySelector('time');
    return {
      node, index, time,
      end: time ? Date.parse(time.dateTime) : Infinity,
      title: (node.querySelector('h2, .album') ?? node).textContent.toLowerCase(),
      price: Number(node.dataset.price),
    };
  });

  function filter() {
    const words = search.value.toLowerCase().trim().split(/\s+/);
    const kind = form?.elements.kind.value;
    const limit = form?.elements.budget.value;
    const now = Date.now();
    let count = 0;
    for (const row of rows) {
      row.node.hidden = row.end <= now || (kind && row.node.dataset.kind !== kind)
        || (limit && row.price > Number(limit)) || !words.every(word => row.title.includes(word));
      if (!row.node.hidden) count++;
    }
    const noun = form ? 'listing' : 'album';
    const label = count ? `${count} ${noun}${count === 1 ? '' : 's'}` : 'No matches';
    if (output.textContent !== label) output.textContent = label;
  }

  function updateTimes() {
    const now = Date.now();
    for (const {time, end} of rows) {
      if (!time || end <= now) continue;
      const minutes = Math.floor((end - now) / 60000);
      const hours = Math.floor(minutes / 60);
      time.textContent = minutes < 1 ? 'Under 1m left'
        : `${hours ? hours + 'h ' : ''}${minutes % 60}m left`;
      time.classList.toggle('urgent', minutes < 60);
    }
    filter();
  }

  if (form) {
    form.hidden = false;
    form.addEventListener('submit', event => event.preventDefault());
    const sort = () => {
      const key = form.elements.order.value;
      rows.sort((a, b) => {
        if (key === 'price') return a.price - b.price || a.index - b.index;
        if (key === 'end') return a.end - b.end || a.index - b.index;
        return a.index - b.index;
      });
      list.replaceChildren(...rows.map(row => row.node));
    };
    form.elements.order.addEventListener('change', sort);
    form.addEventListener('reset', () => requestAnimationFrame(() => { sort(); filter(); }));
    setInterval(updateTimes, 30000);
    document.addEventListener('visibilitychange', () => { if (!document.hidden) updateTimes(); });
  }
  search.hidden = false;
  (form ?? search).addEventListener('input', filter);
  updateTimes();
})();
