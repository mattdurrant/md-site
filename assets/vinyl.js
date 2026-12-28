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
    const details = node.querySelector('details');
    const attribution = credit('');
    attribution.className = 'attribution';
    attribution.hidden = true;
    node.append(attribution);
    details.addEventListener('toggle', () => {
      if (details.open) list.before(attribution);
      else node.append(attribution);
    });
    return { node, list, rows, identity, rank, prices: node.querySelector('.prices'), attribution };
  });
  const rows = groups.flatMap(group => group.rows);
  const money = new Intl.NumberFormat('en-GB', { style: 'currency', currency: 'GBP' });
  const status = document.getElementById('discogs-status');
  const byId = new Map(groups.map(group => [group.node.dataset.album, group]));
  const freshness = 6 * 60 * 60 * 1000;

  function credit(url) {
    const link = document.createElement('a');
    link.href = url;
    link.textContent = 'Data provided by Discogs.';
    link.target = '_blank';
    link.rel = 'noopener';
    return link;
  }

  function addEdition(offer) {
    const group = byId.get(offer.albumId);
    const checked = Date.parse(offer.checked);
    const end = checked + freshness;
    if (!group || !Number.isSafeInteger(offer.releaseId) || offer.releaseId < 1 ||
        !Number.isSafeInteger(offer.copies) || offer.copies < 1 || !Number.isFinite(offer.price) || offer.price <= 0 ||
        !Number.isFinite(checked) || checked > Date.now() || end <= Date.now()) return;
    const url = `https://www.discogs.com/sell/release/${offer.releaseId}`;
    const node = document.createElement('article');
    node.dataset.kind = 'edition';
    node.innerHTML = `<a class="listing" target="_blank" rel="noopener">
      <div class="cover"></div><div><div class="format">Discogs · Vinyl edition</div>
      <h2></h2><div class="edition"></div><strong></strong> <small>+ postage</small>
      <div class="availability"></div></div></a>`;
    node.querySelector('a').href = url;
    node.querySelector('.cover').replaceWith(group.node.querySelector('summary .cover').cloneNode(true));
    const title = group.node.querySelector('.identity h2').textContent;
    node.querySelector('h2').textContent = `${title} – ${group.node.querySelector('.artist').textContent}`;
    node.querySelector('.edition').textContent = offer.edition || `Release ${offer.releaseId}`;
    node.querySelector('strong').textContent = `From ${money.format(offer.price)}`;
    node.querySelector('.availability').textContent =
      `${offer.copies} ${offer.copies === 1 ? 'copy' : 'copies'} worldwide · View on Discogs ↗`;
    node.append(credit(url));
    const row = { node, rank: group.rank, end, url, edition: true, price: offer.price,
      text: `${group.identity} ${offer.edition}`.toLowerCase(), auction: false };
    group.rows.push(row);
    rows.push(row);
  }

  async function loadEditions() {
    status.textContent = 'Checking Discogs prices…';
    try {
      const response = await fetch('/ebay/discogs.json', { cache: 'no-store' });
      if (!response.ok) throw new Error();
      const offers = await response.json();
      for (const offer of offers) addEdition(offer);
      status.textContent = rows.some(row => row.edition) ? '' : 'No recent Discogs prices available.';
    } catch {
      status.textContent = 'Discogs prices are temporarily unavailable.';
    }
    update();
  }

  function compare(a, b) {
    switch (controls.order.value) {
      case 'price': return a.price - b.price || a.rank - b.rank;
      case 'end': return (a.auction ? a.end : Infinity) - (b.auction ? b.end : Infinity) || a.price - b.price;
      case 'default': return Number(b.auction) - Number(a.auction) || a.price - b.price || a.end - b.end;
      default: return a.rank - b.rank || a.price - b.price;
    }
  }

  function describe(group, visible) {
    const ebay = visible.filter(row => !row.edition);
    const editions = visible.filter(row => row.edition);
    const auctions = ebay.filter(row => row.auction);
    const lines = ebay.length ? [`eBay · ${count(ebay.length, 'listing')}`] : [];
    for (const auction of [false, true]) {
      const offers = ebay.filter(row => row.auction === auction);
      if (!offers.length) continue;
      const delivered = offers.filter(row => row.known);
      const minimum = Math.min(...delivered.map(row => row.price));
      const unknown = Math.min(...offers.filter(row => !row.known).map(row => row.price));
      const label = auction ? 'Bids' : 'Buy It Now';
      if (delivered.length) lines.push(`${label} from ${money.format(minimum)} delivered`);
      if (unknown < minimum) lines.push(`${label} from ${money.format(unknown)} + postage`);
    }
    if (auctions.length) lines.push(`${count(auctions.length, 'auction')} · ${auctions.reduce((a,b) => a.end < b.end ? a : b).time.textContent}`);
    if (editions.length) {
      const cheapest = editions.reduce((a, b) => a.price < b.price ? a : b);
      lines.push(`Discogs · ${count(editions.length, 'edition')} from ${money.format(cheapest.price)} + postage`);
      group.attribution.href = cheapest.url;
    }
    group.attribution.hidden = !editions.length;
    group.prices.textContent = lines.join('\n');
  }

  function update() {
    const query = words();
    const kind = controls.kind.value;
    const source = controls.source.value;
    const limit = controls.budget.value;
    const byAlbum = controls.view.value === 'grouped';
    const now = Date.now();
    let shown = 0, editionCount = 0, nextExpiry = Infinity;
    for (const row of rows) {
      if (row.edition && row.end > now) nextExpiry = Math.min(nextExpiry, row.end);
      row.node.hidden = row.end <= now || (source && (row.edition ? 'discogs' : 'ebay') !== source)
        || (kind && row.node.dataset.kind !== kind)
        || (limit && row.price > Number(limit)) || !query.every(word => row.text.includes(word));
      if (row.node.hidden) continue;
      shown++;
      if (row.edition) editionCount++;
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
        else {
          group.prices.textContent = '';
          group.attribution.hidden = true;
        }
      }
      groups.sort((a, b) => a.best && b.best ? compare(a.best, b.best) : Number(!a.best) - Number(!b.best));
      arrange(grouped, groups);
    } else {
      arrange(flat, rows.sort(compare));
    }
    const labels = [];
    if (byAlbum) labels.push(count(groups.filter(g => g.best).length, 'album'));
    if (shown > editionCount) labels.push(count(shown - editionCount, 'listing'));
    if (editionCount) labels.push(count(editionCount, 'Discogs edition'));
    report(shown ? labels.join(' · ') : 'No matches');
    clearTimeout(expiryTimer);
    if (nextExpiry !== Infinity) expiryTimer = setTimeout(update, Math.max(0, nextExpiry - Date.now()));
    else if (rows.some(row => row.edition)) status.textContent = 'Discogs prices have expired. Check back after the next refresh.';
  }
  let expiryTimer;
  form.hidden = false;
  form.addEventListener('submit', event => event.preventDefault());
  form.addEventListener('input', event => {
    if (event.target === controls.source && controls.source.value === 'discogs') controls.kind.value = '';
    if (event.target === controls.kind && controls.kind.value && controls.source.value === 'discogs') controls.source.value = 'ebay';
    update();
  });
  form.addEventListener('reset', () => requestAnimationFrame(update));
  setInterval(update, 30000);
  document.addEventListener('visibilitychange', () => { if (!document.hidden) update(); });
  window.addEventListener('pageshow', update);
  update();
  loadEditions();
})();
