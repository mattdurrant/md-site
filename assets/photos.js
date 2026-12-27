(() => {
  const dialog = document.querySelector('dialog');
  if (!dialog.showModal) return;
  const photos = [...document.querySelectorAll('.grid img')];
  const viewer = dialog.querySelector('img');
  const [close, previous, next] = dialog.querySelectorAll('button');
  previous.hidden = next.hidden = photos.length < 2;
  let index = 0;

  function show(position) {
    index = (position + photos.length) % photos.length;
    const photo = photos[index];
    viewer.src = photo.src;
    viewer.alt = photo.alt;
    dialog.querySelector('output').textContent = photo.alt;
    dialog.querySelector('a').href = photo.parentElement.href;
    if (!dialog.open) dialog.showModal();
  }

  photos.forEach((photo, position) => {
    const link = photo.parentElement;
    link.setAttribute('aria-haspopup', 'dialog');
    link.addEventListener('click', event => {
      if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
      event.preventDefault();
      show(position);
    });
  });
  close.onclick = () => dialog.close();
  previous.onclick = () => show(index - 1);
  next.onclick = () => show(index + 1);
  dialog.addEventListener('keydown', event => {
    if (event.key === 'ArrowLeft') show(index - 1);
    if (event.key === 'ArrowRight') show(index + 1);
  });
  let start;
  viewer.addEventListener('touchstart', event => {
    start = event.touches.length === 1 ? event.touches[0] : null;
  });
  viewer.addEventListener('touchend', event => {
    if (!start) return;
    const dx = event.changedTouches[0].clientX - start.clientX;
    const dy = event.changedTouches[0].clientY - start.clientY;
    if (Math.abs(dx) > Math.max(50, Math.abs(dy))) show(index + (dx < 0 ? 1 : -1));
    start = null;
  });
})();
