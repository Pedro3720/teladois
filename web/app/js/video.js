import { createSync } from './sync.js';

const API = 'https://www.youtube.com/iframe_api';
const LEAD_KEY = 'teladois.video.lead';
const DETAIL_MS = 8_000;
const ROUGH_MS = 30_000;          // o ajuste é um palpite: tempo para a pessoa acertar
const MAX_OFFSET_MS = 1_800_000;
const RETRY_MS = 60_000;          // sem internet: tenta de novo logo
const REFUSED_MS = 10 * 60_000;   // o YouTube recusou este vídeo
const START_MS = 30_000;          // tempo para o player abrir e começar
const API_MS = 20_000;

let apiReady = null;
const loadApi = () => (apiReady ??= new Promise((resolve, reject) => {
  const script = Object.assign(document.createElement('script'), { src: API });
  const giveUp = () => {
    script.remove();
    apiReady = null;
    window.YT = undefined;   // senão o script do YouTube acha que já está carregando e não tenta de novo
    reject(new Error('sem internet'));
  };
  // O primeiro script pode chegar e o que ele carrega, não.
  const timer = setTimeout(giveUp, API_MS);
  window.onYouTubeIframeAPIReady = () => { clearTimeout(timer); resolve(window.YT); };
  script.onerror = () => { clearTimeout(timer); giveUp(); };
  document.head.append(script);
}));

// Vídeo do podcast no lugar da capa. Mudo: o som é o do PC. Em qualquer dúvida ou erro, volta a capa.
export function startVideo($, { send, position, isShown, onActive }) {
  const body = document.body;
  let video = null;        // { id, title, offsetMs, rough }
  let player = null;
  let playerId = '';
  let ready = false;
  let creating = false;
  let aliveAt = 0;         // última vez que o player estava como deveria
  let played = false;
  let askedRate = 0;
  let askedAt = 0;
  let failedId = '';
  let retryAt = 0;
  let retriedAt = 0;
  let detailTimer = null;
  let askedFor = '';       // vídeo em que o ajuste já foi pedido
  let reportedAt = 0;
  const savedLead = Number(localStorage.getItem(LEAD_KEY));
  const sync = createSync({ lead: savedLead > 0 && savedLead <= 3 ? savedLead : 0.8, onLead: (v) => localStorage.setItem(LEAD_KEY, v.toFixed(2)) });

  function detail(on) {
    clearTimeout(detailTimer);
    body.classList.toggle('is-video-detail', on);
    if (on) detailTimer = setTimeout(() => detail(false), video?.rough ? ROUGH_MS : DETAIL_MS);
  }

  function show(on) {
    if (body.classList.toggle('has-video', on)) {
      if (video.rough && askedFor !== video.id) { askedFor = video.id; detail(true); }
      return;
    }
    detail(false);
    onActive(false);
  }

  function destroy() {
    try { player?.destroy(); } catch { /* o player já tinha sumido */ }
    player = null;
    playerId = '';
    ready = false;
    played = false;
    askedRate = 0;
    $('video').replaceChildren();
    sync.reset();
  }

  function fail(wait) {
    failedId = playerId;
    retryAt = Date.now() + wait;
    destroy();
    show(false);
  }

  async function create(id) {
    creating = true;
    playerId = id;
    try {
      const YT = await loadApi();
      if (video?.id !== id || !isShown()) return;
      const slot = document.createElement('div');
      $('video').replaceChildren(slot);
      aliveAt = Date.now();
      const mine = new YT.Player(slot, {
        videoId: id,
        playerVars: {
          autoplay: 1, mute: 1, controls: 0, playsinline: 1, rel: 0, disablekb: 1, fs: 0, iv_load_policy: 3,
          start: Math.max(0, Math.floor(wanted() ?? 0)), origin: location.origin,
          ...(video.rough ? { cc_load_policy: 1 } : {}),   // a legenda serve de guia para acertar
        },
        events: {
          onReady: () => { if (player === mine) { ready = true; aliveAt = Date.now(); mine.mute(); tick(); } },
          onError: () => { if (player === mine) fail(REFUSED_MS); },
          onAutoplayBlocked: () => { if (player === mine) fail(REFUSED_MS); },
        },
      });
      player = mine;
    } catch {
      if (playerId === id) fail(RETRY_MS);
    } finally {
      creating = false;
    }
  }

  // Onde o vídeo deveria estar, em segundos; null quando o PC não está nesse episódio.
  function wanted() {
    const now = position();
    return video && now && now.title === video.title ? now.seconds + video.offsetMs / 1000 : null;
  }

  // O YouTube só aceita algumas velocidades; nas outras o vídeo nunca acompanharia o som.
  function rateFits(rate, now) {
    if (askedRate !== rate) {
      askedRate = rate;
      askedAt = retriedAt = now;
      player.setPlaybackRate(rate);
    } else if (!sync.nudging() && player.getPlaybackRate() !== rate && now - retriedAt > 1_000) {
      retriedAt = now;   // o player às vezes responde atrasado: pede de novo
      player.setPlaybackRate(rate);
    }
    return sync.nudging() || player.getPlaybackRate() === rate || now - askedAt < 2_000;
  }

  function tick() {
    const now = Date.now();
    const target = wanted();
    if (target === null || (player && playerId !== video.id)) {
      if (player) destroy();
      show(false);
      if (target === null) return;
    }
    if (!isShown()) {
      if (ready && player.getPlayerState() === 1) player.pauseVideo();
      aliveAt = now;
      onActive(false);
      return;
    }
    if (!player) {
      if (!creating && !(failedId === video.id && now < retryAt)) create(video.id);
      return;
    }
    if (!ready) {
      if (now - aliveAt > START_MS) fail(RETRY_MS);
      return;
    }

    const { playing, rate } = position();
    const length = player.getDuration();
    const inside = target >= 0 && (!length || target < length - 1) && rateFits(rate, now);
    const wantPlaying = playing && inside;
    const state = player.getPlayerState();
    if (state === 1) played = true;
    if (!wantPlaying || state === 1) aliveAt = now;
    if (now - aliveAt > START_MS) {
      // Internet que caiu ou anúncio comprido: tenta logo. Se nem começou pela segunda vez, é recusa.
      fail(played || state === 3 || failedId !== video.id ? RETRY_MS : REFUSED_MS);
      return;
    }
    show(inside);
    onActive(wantPlaying);
    if (!player.isMuted()) player.mute();
    if (!inside) { if (state === 1) player.pauseVideo(); return; }

    const current = player.getCurrentTime();
    const action = sync.step({ now, target, current, wantPlaying, state, rate });
    if (action?.speed) { askedAt = now; player.setPlaybackRate(action.speed); }
    if (action?.play) player.playVideo();
    if (action?.pause) player.pauseVideo();
    if (action?.seekTo !== undefined) player.seekTo(action.seekTo, true);
    if (!action && wantPlaying && state === 1 && now - reportedAt > 10_000) {
      reportedAt = now;
      send({ type: 'videoDiff', ms: Math.round((current - target) * 1000) });
    }
  }

  function renderOffset() {
    const s = (video?.offsetMs ?? 0) / 1000;
    const abs = Math.abs(s);
    const text = abs < 60 ? `${abs.toFixed(1)} s` : `${Math.floor(abs / 60)}:${(abs % 60).toFixed(1).padStart(4, '0')}`;
    $('video-offset').textContent = s === 0 ? 'No tempo' : `${s > 0 ? '+' : '-'}${text.replace('.', ',')}`;
    body.classList.toggle('is-video-rough', video?.rough === true);
  }

  // Cada toque com as informações abertas renova os 8 s; no próprio vídeo, o clique abre e fecha.
  document.addEventListener('pointerup', () => { if (body.classList.contains('is-video-detail')) detail(true); });
  $('video').addEventListener('click', () => detail(!body.classList.contains('is-video-detail')));
  document.addEventListener('click', (e) => {
    const step = Number(e.target.closest('[data-offset]')?.dataset.offset);
    if (!step || !video) return;
    video.offsetMs = Math.max(-MAX_OFFSET_MS, Math.min(MAX_OFFSET_MS, video.offsetMs + step));
    video.rough = false;
    renderOffset();
    send({ type: 'videoOffset', id: video.id, ms: video.offsetMs });
    tick();
  });
  document.addEventListener('visibilitychange', tick);
  setInterval(tick, 250);
  renderOffset();

  return {
    onMessage(msg) {
      if (msg.type !== 'video') return;
      video = msg.id ? { id: msg.id, title: msg.title, offsetMs: msg.offsetMs ?? 0, rough: msg.rough === true } : null;
      renderOffset();
      tick();
    },
    onOnline(online) { if (!online) { video = null; tick(); } },
    onPage: tick,
  };
}
