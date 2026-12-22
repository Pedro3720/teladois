// Mantém o vídeo do celular junto do áudio do PC. Só decide; quem mexe no player é o video.js.
const TOLERANCE = 0.4;
const JUMP = 3;            // acima disso foi um pulo da pessoa: vale na hora
const MIN_GAP = 5_000;
const SETTLE = 800;        // depois de voltar a tocar, o relógio do player leva um instante para firmar
const GIVE_UP = 3;
const BACK_OFF = 30_000;
const PLAY_GAP = 2_000;

export function createSync({ lead = 0.8, onLead = () => {} } = {}) {
  let lastSeek = -Infinity;
  let lastPlay = -Infinity;
  let landing = 0;         // para onde foi o último salto
  let playingSince = null;
  let measuring = false;   // houve um salto e o resultado dele ainda não foi medido
  let misses = 0;
  let expected = null;     // onde o PC estaria se ninguém tivesse pulado

  function step({ now, target, current, wantPlaying, state, rate }) {
    const jumped = expected && Math.abs(target - (expected.target + (wantPlaying ? ((now - expected.now) / 1000) * rate : 0))) > JUMP;
    expected = { now, target };
    if (jumped) misses = 0;   // pulo da pessoa: vale na hora, mesmo depois de saltos que não pegaram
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
    const gap = misses >= GIVE_UP ? BACK_OFF : Math.abs(behind) > JUMP ? 1_000 : MIN_GAP;
    if (now - lastSeek < gap) return null;
    lastSeek = now;
    playingSince = null;
    measuring = true;
    landing = target + lead * rate;
    return { seekTo: landing };
  }

  return { step, reset() { lastSeek = -Infinity; lastPlay = -Infinity; playingSince = null; measuring = false; misses = 0; expected = null; } };
}
