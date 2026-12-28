(() => {
  const search = document.querySelector('input[type=search]');
  if (!search) return;
  search.hidden = false;
  const output = document.querySelector('output');
  const words = () => search.value.toLowerCase().trim().split(/\s+/);
  const count = (n, noun) => `${n} ${noun}${n === 1 ? '' : 's'}`;
  function report(label) {
    if (output.textContent !== label) output.textContent = label;
  }

  const shelf = document.querySelector('.shelf, .wanted');
  if (shelf) {
    const albums = Array.from(shelf.children, (node, index) => ({
      node, index, artist: node.dataset.artist, year: Number(node.dataset.year),
      text: node.querySelector('.info, .album').textContent.toLowerCase()
    }));
    const filter = () => {
      const query = words();
      let shown = 0;
      for (const album of albums) {
        album.node.hidden = !query.every(word => album.text.includes(word));
        if (!album.node.hidden) shown++;
      }
      report(shown ? count(shown, 'album') : 'No matches');
    };
    const order = document.getElementById('shelf-order');
    if (order) {
      order.hidden = false;
      const sort = () => {
        albums.sort((a, b) => {
          if (order.value === 'artist') return a.artist.localeCompare(b.artist, 'en') || a.index - b.index;
          if (order.value === 'old') return (a.year || Infinity) - (b.year || Infinity) || a.index - b.index;
          if (order.value === 'new') return b.year - a.year || a.index - b.index;
          return a.index - b.index;
        });
        shelf.replaceChildren(...albums.map(a => a.node));
      };
      order.addEventListener('change', sort);
      sort();
    }
    search.addEventListener('input', filter);
    filter();
    return;
  }

  const form = search.form;
  const controls = form.elements;
  const grouped = document.querySelector('.groups');
  const flat = document.querySelector('.flat');
  const groups = Array.from(grouped.children, node => {
    const identity = node.querySelector('.identity').textContent.toLowerCase();
    const list = node.querySelector('.listings');
    const rank = Number(node.dataset.rank) || Infinity;
    const rows = Array.from(list.children, article => {
      const time = article.querySelector('time');
      return {
        node: article, rank, time, end: time ? Date.parse(time.dateTime) : Infinity,
        text: `${identity} ${article.querySelector('h2').textContent.toLowerCase()}`,
        price: Number(article.dataset.price), known: article.dataset.postage === 'known',
        auction: article.dataset.kind === 'auction'
      };
    });
    return { node, list, rows, prices: node.querySelector('.prices') };
  });
  const rows = groups.flatMap(group => group.rows);
  const money = new Intl.NumberFormat('en-GB', { style: 'currency', currency: 'GBP' });

  function compare(a, b) {
    switch (controls.order.value) {
      case 'price': return a.price - b.price || a.rank - b.rank;
      case 'end': return a.end - b.end || a.price - b.price;
      case 'default': return Number(b.auction) - Number(a.auction) || a.price - b.price || a.end - b.end;
      default: return a.rank - b.rank || a.price - b.price;
    }
  }

  function describe(group, visible) {
    const auctions = visible.filter(row => row.auction);
    const lines = [count(visible.length, 'listing')];
    for (const auction of [false, true]) {
      const offers = visible.filter(row => row.auction === auction);
      if (!offers.length) continue;
      const delivered = offers.filter(row => row.known);
      const minimum = Math.min(...delivered.map(row => row.price));
      const unknown = Math.min(...offers.filter(row => !row.known).map(row => row.price));
      const label = auction ? 'Bids' : 'Buy It Now';
      if (delivered.length) lines.push(`${label} from ${money.format(minimum)} delivered`);
      if (unknown < minimum) lines.push(`${label} from ${money.format(unknown)} + postage`);
    }
    if (auctions.length) lines.push(`${count(auctions.length, 'auction')} · ${auctions.reduce((a,b) => a.end < b.end ? a : b).time.textContent}`);
    group.prices.textContent = lines.join('\n');
  }

  function update() {
    const query = words();
    const kind = controls.kind.value;
    const limit = controls.budget.value;
    const byAlbum = controls.view.value === 'grouped';
    const now = Date.now();
    let shown = 0;
    for (const row of rows) {
      row.node.hidden = row.end <= now || (kind && row.node.dataset.kind !== kind)
        || (limit && row.price > Number(limit)) || !query.every(word => row.text.includes(word));
      if (row.node.hidden) continue;
      shown++;
      if (row.time) {
        const mins = Math.floor((row.end - now) / 60000);
        const hours = Math.floor(mins / 60);
        row.time.textContent = mins < 1 ? 'Under 1m left' : `${hours ? hours + 'h ' : ''}${mins % 60}m left`;
        row.time.classList.toggle('urgent', mins < 60);
      }
    }
    flat.hidden = byAlbum;
    grouped.hidden = !byAlbum;
    // Only move nodes when order or view changes, preserving open groups and keyboard focus.
    function arrange(parent, entries) {
      entries.forEach(({node}, i) => {
        if (parent.children[i] !== node) parent.insertBefore(node, parent.children[i] ?? null);
      });
    }
    if (byAlbum) {
      for (const group of groups) {
        group.rows.sort(compare);
        arrange(group.list, group.rows);
        const visible = group.rows.filter(row => !row.node.hidden);
        group.best = visible[0];
        group.node.hidden = !visible.length;
        if (visible.length) describe(group, visible);
      }
      groups.sort((a, b) => a.best && b.best ? compare(a.best, b.best) : Number(!a.best) - Number(!b.best));
      arrange(grouped, groups);
    } else {
      arrange(flat, rows.sort(compare));
    }
    const albums = count(groups.filter(g => g.best).length, 'album');
    report(shown ? `${byAlbum ? albums + ' · ' : ''}${count(shown, 'listing')}` : 'No matches');
  }
  form.hidden = false;
  form.addEventListener('submit', event => event.preventDefault());
  form.addEventListener('input', update);
  form.addEventListener('reset', () => requestAnimationFrame(update));
  setInterval(update, 30000);
  document.addEventListener('visibilitychange', () => { if (!document.hidden) update(); });
  update();
})();
