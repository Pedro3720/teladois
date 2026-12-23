import { test } from 'node:test';
import assert from 'node:assert/strict';
import { createSync } from '../../app/js/sync.js';

// Player e PC simulados, em passos de 250 ms. Um salto deixa o vídeo parado por `delay` segundos.
function world({ delay = 0.8, stuck = false, frozenSpeed = false } = {}) {
  const w = {
    now: 0, pc: 600, video: 600, playing: true, rate: 1, state: 1, resumeAt: 0, seeks: [], jitter: 0,
    speed: null, sync: createSync(),
    run(seconds) {
      for (let i = 0; i < seconds * 4; i += 1) {
        w.now += 250;
        if (w.playing) w.pc += 0.25 * w.rate;
        if (w.state === 3 && w.now >= w.resumeAt) w.state = w.after;
        else if (w.state === 1) w.video += 0.25 * (w.speed ?? w.rate);
        const target = w.pc + (i % 2 ? w.jitter : -w.jitter);
        const a = w.sync.step({ now: w.now, target, current: w.video, wantPlaying: w.playing, state: w.state, rate: w.rate });
        if (a?.speed && !frozenSpeed) w.speed = a.speed === w.rate ? null : a.speed;
        if (a?.pause) w.state = 2;
        if (a?.play) { w.state = 3; w.after = 1; w.resumeAt = w.now + 300; }
        if (a?.seekTo !== undefined) {
          w.seeks.push(w.now);
          if (stuck) continue;
          w.after = w.state;
          w.video = a.seekTo;
          w.state = 3;
          w.resumeAt = w.now + (w.after === 1 ? (typeof delay === 'function' ? delay() : delay) * 1000 : 100);
        }
      }
      return w;
    },
    error: () => Math.abs(w.pc - w.video),
  };
  return w;
}

for (const delay of [0.3, 0.8, 2]) {
  test(`acerta em até três saltos e depois fica quieto (atraso de ${delay} s)`, () => {
    const w = world({ delay });
    w.pc += 100;
    w.run(20);
    assert.ok(w.seeks.length <= 3, `${w.seeks.length} saltos`);
    assert.ok(w.error() <= 0.3, `erro ${w.error()}`);
    const before = w.seeks.length;
    w.run(600);
    assert.equal(w.seeks.length, before);
  });
}

test('dez pulos seguidos', () => {
  const w = world();
  for (let i = 0; i < 10; i += 1) { w.pc += 15; w.run(1); }
  w.run(10);
  assert.ok(w.error() <= 0.3, `erro ${w.error()}`);
});

test('pausa longa e volta', () => {
  const w = world().run(5);
  w.playing = false;
  w.run(1800);
  assert.equal(w.state, 2);
  w.playing = true;
  w.run(10);
  assert.ok(w.error() <= 0.3, `erro ${w.error()}`);
});

test('velocidade 1,5x', () => {
  const w = world();
  w.rate = 1.5;
  w.pc += 60;
  w.run(20);
  assert.ok(w.error() <= 0.3, `erro ${w.error()}`);
});

test('oscilação pequena não faz o vídeo pular', () => {
  const w = world();
  w.jitter = 0.2;
  w.run(120);
  assert.deepEqual(w.seeks, []);
});

test('demora do salto que varia: encosta pela velocidade, sem ficar saltando', () => {
  let n = 0;
  const w = world({ delay: () => (n++ % 2 ? 0.2 : 2.4) });
  w.pc += 100;
  w.run(25);
  assert.equal(w.seeks.length, 1);
  assert.ok(w.error() <= 0.3, `erro ${w.error()}`);
  assert.equal(w.speed, null);
  for (const step of [-1.2, 1.2]) {
    w.pc += step;
    w.run(8);
    assert.ok(w.error() <= 0.2, `erro ${w.error()}`);
    assert.equal(w.speed, null);
  }
  assert.equal(w.seeks.length, 1);
});

test('vários toques de meio segundo seguidos', () => {
  const w = world().run(3);
  for (let i = 0; i < 10; i += 1) { w.pc -= 0.5; w.run(0.25); }
  w.run(20);
  assert.ok(w.error() <= 0.3, `erro ${w.error()}`);
  assert.equal(w.speed, null);
});

test('pausar no meio do acerto devolve a velocidade', () => {
  const w = world().run(3);
  w.pc += 2;
  w.run(1);
  assert.equal(w.speed, 1.5);
  w.playing = false;
  w.run(2);
  assert.equal(w.speed, null);
  assert.equal(w.state, 2);
});

test('página escondida no meio do acerto não desliga a correção por velocidade', () => {
  const w = world().run(3);
  w.pc += 2;
  w.run(1);
  w.now += 30_000; w.pc += 30; w.state = 2;   // o video.js pausa e para de chamar
  w.run(20);
  assert.equal(w.speed, null);
  const before = w.seeks.length;
  w.video -= 1;
  w.run(10);
  assert.equal(w.seeks.length, before);
  assert.ok(w.error() <= 0.3, `erro ${w.error()}`);
});

test('mudar a velocidade no PC no meio do acerto', () => {
  const w = world().run(3);
  w.pc += 2;
  w.run(1);
  w.rate = 1.5;
  w.speed = null;   // o video.js aplica a velocidade nova do PC
  w.run(15);
  assert.ok(w.error() <= 0.3, `erro ${w.error()}`);
  assert.equal(w.speed, null);
});

test('no 2x não há velocidade maior: salta', () => {
  const w = world().run(3);
  w.rate = 2;
  w.pc += 2;
  w.run(20);
  assert.ok(w.seeks.length >= 1);
  assert.ok(w.error() <= 0.3, `erro ${w.error()}`);
});

test('velocidade que não pega: depois de 20 s, volta a saltar com 5 s entre as correções', () => {
  const w = world({ stuck: true, frozenSpeed: true });
  w.pc += 0.6;
  w.run(120);
  assert.ok(w.seeks.length >= 3);
  for (let i = 1; i < w.seeks.length; i += 1) assert.ok(w.seeks[i] - w.seeks[i - 1] >= 5_000);
});

test('salto que não pega (anúncio) passa a esperar 30 s', () => {
  const w = world({ stuck: true });
  w.pc += 100;
  w.run(100);
  assert.ok(w.seeks.length <= 7, `${w.seeks.length} saltos`);
  assert.ok(w.seeks.at(-1) - w.seeks.at(-2) >= 30_000);
});

test('pulo da pessoa vale na hora mesmo depois de desistir', () => {
  const w = world({ stuck: true });
  w.pc += 100;
  w.run(20);
  const before = w.seeks.length;
  w.pc += 15;
  w.run(1);
  assert.equal(w.seeks.length, before + 1);
});

test('pausado e fora do lugar: um salto só, sem tocar', () => {
  const w = world().run(2);
  w.playing = false;
  w.run(1);
  w.pc += 15;
  w.run(10);
  assert.equal(w.seeks.length, 1);
  assert.equal(w.state, 2);
  assert.ok(w.error() <= 0.3);
});
