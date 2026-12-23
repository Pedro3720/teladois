// Mantém o vídeo do celular junto do áudio do PC. Só decide; quem mexe no player é o video.js.
const TOLERANCE = 0.25;
const JUMP = 3;            // acima disso foi um pulo da pessoa: vale na hora
const MIN_GAP = 5_000;
const SETTLE = 800;        // depois de voltar a tocar, o relógio do player leva um instante para firmar
const GIVE_UP = 3;
const BACK_OFF = 30_000;
const PLAY_GAP = 2_000;
// Perto do ponto, o salto erra mais do que conserta (no A54 a demora dele variou 1,6 s): muda a velocidade até encostar.
const SPEEDS = [0.25, 0.5, 0.75, 1, 1.25, 1.5, 1.75, 2];
const CLOSE = 0.1;
const HIDDEN_MS = 2_000;   // sem passos por mais que isso, a página estava escondida
const NUDGE_MS = 20_000;   // se em 20 s não encostou, a velocidade não pegou: salta

export function createSync({ lead = 0.8, onLead = () => {} } = {}) {
  let lastSeek = -Infinity;
  let lastPlay = -Infinity;
  let landing = 0;         // para onde foi o último salto
  let playingSince = null;
  let measuring = false;   // houve um salto e o resultado dele ainda não foi medido
  let misses = 0;
  let nudge = null;        // { base, dir, since } enquanto a velocidade está mudada
  let nudgeFailed = false;
  let lastStep = -Infinity;
  let expected = null;     // onde o PC estaria se ninguém tivesse pulado

  function step({ now, target, current, wantPlaying, state, rate }) {
    const moved = expected ? Math.abs(target - (expected.target + (wantPlaying ? ((now - expected.now) / 1000) * rate : 0))) : 0;
    const jumped = moved > JUMP;
    const hidden = now - lastStep > HIDDEN_MS;
    lastStep = now;
    if (moved > 0.25) { measuring = false; nudgeFailed = false; if (nudge) nudge.since = now; }   // o ajuste mudou no meio: não dá para medir este salto
    expected = { now, target };
    if (jumped) misses = 0;   // pulo da pessoa: vale na hora, mesmo depois de saltos que não pegaram
    if (nudge && nudge.base !== rate) nudge = null;   // o PC mudou de velocidade, e ela já foi trocada
    if (nudge) {
      const left = (target - current) * nudge.dir;
      const late = now - nudge.since > NUDGE_MS;
      if (wantPlaying && left > CLOSE && left <= JUMP * 1.5 && !late && !hidden) return state === 1 || state === 3 ? null : { play: true };
      nudge = null;
      nudgeFailed = late && !hidden;
      return { speed: rate };
    }
    if (!wantPlaying) {
      playingSince = null;
      measuring = false;
      lastPlay = -Infinity;
      if (state === 1) return { pause: true };
      if (state === 2 && Math.abs(target - current) > TOLERANCE && now - lastSeek > 1_000) {
        lastSeek = now;
        return { seekTo: target };
      }
      return null;
    }
    if (state === 3 && now - lastSeek < 10_000) { playingSince = null; return null; }
    if (state !== 1) {
      playingSince = null;
      if (now - lastPlay < PLAY_GAP) return null;
      lastPlay = now;
      return { play: true };
    }
    playingSince ??= now;
    if (now - playingSince < SETTLE) return null;
    const behind = target - current;
    if (measuring) {
      measuring = false;
      const landed = Math.abs(current - landing) < JUMP + ((now - lastSeek) / 1000) * rate;
      if (!landed) misses += 1;
      else if (Math.abs(behind) >= JUMP) misses = 0;   // a pessoa pulou de novo no meio do salto
      else {
        lead = Math.min(3, Math.max(0, lead + (behind / rate) * 0.7));
        onLead(lead);
        misses = Math.abs(behind) <= TOLERANCE ? 0 : misses + 1;
      }
    }
    if (Math.abs(behind) <= TOLERANCE) { misses = 0; return null; }
    const dir = Math.sign(behind);
    const at = SPEEDS.indexOf(rate);
    const speed = (Math.abs(behind) > 1 && SPEEDS[at + 2 * dir]) || SPEEDS[at + dir];
    if (Math.abs(behind) <= JUMP && !nudgeFailed && SPEEDS.includes(rate) && speed) {
      nudge = { base: rate, dir, since: now };
      misses = 0;
      return { speed };
    }
    const gap = misses >= GIVE_UP ? BACK_OFF : Math.abs(behind) > JUMP ? 1_000 : MIN_GAP;
    if (now - lastSeek < gap) return null;
    lastSeek = now;
    playingSince = null;
    measuring = true;
    landing = target + lead * rate;
    return { seekTo: landing };
  }

  return { step, nudging: () => nudge !== null, reset() { nudge = null; nudgeFailed = false; lastSeek = -Infinity; lastPlay = -Infinity; playingSince = null; measuring = false; misses = 0; expected = null; } };
}
