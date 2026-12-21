import { test } from 'node:test';
import assert from 'node:assert/strict';
import { pad2, formatClock, formatWeekday, formatTrackTime, reconnectDelay, currentPosition } from '../../app/js/format.js';

test('pad2 completa com zero', () => {
  assert.equal(pad2(3), '03');
  assert.equal(pad2(12), '12');
});

test('formatClock devolve hora e minuto com dois dígitos', () => {
  assert.deepEqual(formatClock(new Date(2026, 9, 14, 9, 5)), { hh: '09', mm: '05' });
});

test('formatWeekday em maiúsculas com ponto', () => {
  assert.equal(formatWeekday(new Date(2026, 9, 14)), 'QUA.');
  assert.equal(formatWeekday(new Date(2026, 9, 18)), 'DOM.');
});

test('formatTrackTime em m:ss e nunca negativo', () => {
  assert.equal(formatTrackTime(0), '0:00');
  assert.equal(formatTrackTime(97_400), '1:37');
  assert.equal(formatTrackTime(-500), '0:00');
  assert.equal(formatTrackTime(7_425_000), '2:03:45');
  assert.equal(formatTrackTime(3_600_000), '1:00:00');
});

test('reconnectDelay segue 1 s, 2 s, 5 s e fica em 5 s', () => {
  assert.deepEqual([0, 1, 2, 3, 10].map(reconnectDelay), [1000, 2000, 5000, 5000, 5000]);
});

test('currentPosition anda só tocando e para na duração', () => {
  const playing = { state: 'playing', positionMs: 10_000, durationMs: 12_000 };
  assert.equal(currentPosition(playing, 1000, 2500), 11_500);
  assert.equal(currentPosition(playing, 1000, 9000), 12_000);
  const paused = { ...playing, state: 'paused' };
  assert.equal(currentPosition(paused, 1000, 9000), 10_000);
  const noDuration = { state: 'playing', positionMs: 1000, durationMs: 0 };
  assert.equal(currentPosition(noDuration, 0, 500), 1500);
});
