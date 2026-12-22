import { currentPosition, formatTrackTime } from './format.js';

const ACTIONS = ['toggle', 'next', 'prev', 'back15', 'forward15'];

// Música do PC: estado, capa e botões.
export function startMusic($, { send, coverUrl = (id) => `media/capa?id=${encodeURIComponent(id)}` }) {
  const body = document.body;
  let media = { state: 'none' };
  let receivedAt = 0;
  let coverId = '';

  const hasMedia = () => media.state === 'playing' || media.state === 'paused';

  function renderProgress() {
    const show = hasMedia() && media.durationMs > 0;
    $('progress').hidden = !show;
    if (!show) return;
    const pos = currentPosition(media, receivedAt, Date.now());
    $('progress-fill').style.width = `${(pos / media.durationMs) * 100}%`;
    $('elapsed').textContent = formatTrackTime(pos);
    $('remaining').textContent = `-${formatTrackTime(media.durationMs - pos)}`;
  }

  function render() {
    const playing = media.state === 'playing';
    const has = hasMedia();
    body.classList.toggle('has-media', has);
    body.classList.toggle('is-paused', media.state === 'paused');
    $('music-empty').hidden = has;
    $('track-title').textContent = has ? media.title : '';
    $('track-artist').textContent = has ? media.artist : '';
    for (const id of ['btn-back15', 'btn-forward15']) $(id).hidden = !(has && media.canSeek);
    $('btn-toggle').setAttribute('aria-label', playing ? 'Pausar' : 'Tocar');
    renderProgress();
  }

  function applyCover(id) {
    if (id === coverId) return;
    coverId = id;
    const cover = $('cover');
    if (!id) {
      cover.style.backgroundImage = '';
      cover.classList.remove('has-image');
      return;
    }
    const img = new Image();
    img.onload = () => {
      if (coverId !== id) return;
      cover.style.backgroundImage = `url("${img.src}")`;
      cover.classList.add('has-image');
    };
    img.src = coverUrl(id);
  }

  function onOnline(online) {
    if (online) return;
    media = { state: 'none' };
    applyCover('');
    render();
  }

  function onMessage(msg) {
    if (msg.type !== 'media') return;
    media = msg.state === 'playing' || msg.state === 'paused'
      ? { state: msg.state, title: msg.title ?? '', artist: msg.artist ?? '', positionMs: msg.positionMs ?? 0, durationMs: msg.durationMs ?? 0, canSeek: msg.canSeek === true, rate: msg.rate || 1 }
      : { state: 'none' };
    receivedAt = Date.now();
    applyCover(hasMedia() ? (msg.coverId ?? '') : '');
    render();
  }

  document.addEventListener('click', (e) => {
    const button = e.target.closest('[data-action]');
    if (!button || !ACTIONS.includes(button.dataset.action)) return;
    send({ type: 'cmd', action: button.dataset.action });
  });

  setInterval(renderProgress, 1000);
  render();
  // Para o vídeo do podcast: onde o PC está agora; null sem nada tocando.
  const position = () => (hasMedia()
    ? { title: media.title, seconds: currentPosition(media, receivedAt, Date.now()) / 1000, playing: media.state === 'playing', rate: media.rate }
    : null);
  return { onMessage, onOnline, position };
}
