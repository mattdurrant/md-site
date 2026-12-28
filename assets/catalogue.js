(() => {
  const shelf = document.querySelector('.shelf');
  const search = document.querySelector('.tools input');
  const ownership = document.getElementById('ownership');
  const artist = document.getElementById('artist');
  const period = document.getElementById('period');
  const more = document.getElementById('more');
  const output = document.querySelector('.album-count');
  const normal = text => text.toLowerCase().normalize('NFD').replace(/\p{M}/gu, '');
  const number = n => n.toLocaleString('en-GB');
  const cards = new Map(Array.from(shelf.children, node => [node.dataset.id, node]));
  const initial = cards.size;
  let limit = initial;
  let catalogue = Array.from(cards, ([id, node]) => ({
    id, owned: node.dataset.owned === 'owned', text: normal(node.querySelector('.info').textContent)
  }));
  let warning = '';

  const batches = new Map();
  async function loadTracks(album, container) {
    container.textContent = 'Loading tracks…';
    try {
      if (!batches.has(album.file)) {
        batches.set(album.file, fetch(`tracks/${album.file}.json`).then(response => {
          if (!response.ok) throw new Error();
          return response.json();
        }));
      }
      const tracks = (await batches.get(album.file))[album.id];
      const list = document.createElement('ol');
      for (const track of tracks) {
        const item = document.createElement('li');
        const link = document.createElement('a');
        link.href = track.url;
        link.textContent = track.name;
        item.append(link);
        if (track.stars) {
          const stars = document.createElement('span');
          stars.setAttribute('aria-label', `${track.stars} out of 5`);
          stars.textContent = '★'.repeat(track.stars).padEnd(5, '☆');
          item.append(' ', stars);
        }
        list.append(item);
      }
      container.replaceChildren(list);
    } catch {
      batches.delete(album.file);
      container.textContent = 'Tracks unavailable. Open the album on Spotify.';
    }
  }

  function card(album) {
    if (cards.has(album.id)) return cards.get(album.id);
    const node = document.createElement('article');
    node.dataset.id = album.id;
    node.dataset.owned = album.owned ? 'owned' : 'wanted';
    node.innerHTML = `<a class="info"><div class="cover"></div>
      <div class="stats"><b></b><strong></strong></div><h2></h2></a>`;
    const info = node.querySelector('a');
    info.href = `https://open.spotify.com/album/${album.id}`;
    const cover = info.querySelector('.cover');
    if (album.image) {
      const img = new Image();
      img.loading = 'lazy';
      img.alt = '';
      img.src = album.image;
      cover.append(img);
    } else cover.innerHTML = '<span class="record"></span>';
    if (album.owned) cover.insertAdjacentHTML('beforeend', '<span class="owned">On vinyl</span>');
    info.querySelector('b').textContent = `#${album.rank}`;
    info.querySelector('b').after(album.year ?? '');
    info.querySelector('strong').textContent = `${album.score}%`;
    info.querySelector('h2').textContent = album.title;
    info.append(album.artists.join(', '));
    if (album.count) {
      const details = document.createElement('details');
      details.innerHTML = '<summary></summary><div></div>';
      details.firstChild.textContent = `Tracks (${album.count})`;
      details.addEventListener('toggle', () => loadTracks(album, details.lastChild), { once: true });
      node.append(details);
    }
    cards.set(album.id, node);
    return node;
  }

  function display(append = false) {
    const words = normal(search.value.trim()).split(/\s+/);
    const matches = catalogue.filter(a =>
      (!ownership?.value || a.owned === (ownership.value === 'owned')) &&
      (!artist?.value || a.artists.includes(artist.value)) &&
      (!period?.value || String(a.year).startsWith(period.value)) &&
      words.every(word => a.text.includes(word)));
    const start = append ? shelf.children.length : 0;
    limit = append ? limit + 50 : initial;
    const nodes = matches.slice(start, limit).map(card);
    if (append) {
      shelf.append(...nodes);
      nodes[0]?.querySelector('a').focus({ preventScroll: true });
    } else shelf.replaceChildren(...nodes);
    more.hidden = matches.length <= limit;
    const count = `${number(matches.length)} ${matches.length === 1 ? 'album' : 'albums'}`;
    output.textContent = (matches.length === 0 ? 'No matches' : more.hidden ? count :
      `Showing ${number(limit)} of ${count}`) + warning;
  }

  async function loadCatalogue() {
    try {
      const response = await fetch('catalogue.json');
      if (!response.ok) throw new Error();
      const albums = await response.json();
      const ids = [...cards.keys()];
      if (albums.length < initial || ids.some((id, i) => albums[i].id !== id)) throw new Error();
      for (const a of albums) a.text = normal(`${a.title} ${a.artists.join(' ')} ${a.year ?? ''} #${a.rank}`);
      const names = [...new Set(albums.flatMap(a => a.artists).filter(Boolean))];
      const options = document.createDocumentFragment();
      for (const name of names.sort(new Intl.Collator('en-GB').compare)) options.append(new Option(name, name));
      artist.append(options);
      const years = [...new Set(albums.map(a => a.year).filter(Boolean))].sort((a,b) => b-a);
      for (const decade of new Set(years.map(y => Math.floor(y/10)))) {
        period.add(new Option(`${decade}0s`, String(decade)));
      }
      for (const year of years) period.add(new Option(year, year));
      catalogue = albums;
      search.placeholder = `Search all ${number(albums.length)} albums`;
      artist.hidden = period.hidden = false;
    } catch {
      warning = ` · Full catalogue unavailable. Searching the top ${initial} only.`;
    }
    if (search.value || ownership?.value || artist.value || period.value || warning) display();
    else if (catalogue.length > initial) {
      more.hidden = false;
      output.textContent = `Showing ${number(initial)} of ${number(catalogue.length)} albums`;
    }
  }

  search.hidden = false;
  if (ownership) ownership.hidden = false;
  search.addEventListener('input', () => display());
  for (const select of [artist, period, ownership]) select?.addEventListener('change', () => display());
  more.addEventListener('click', () => display(true));
  if (artist) loadCatalogue();
})();
