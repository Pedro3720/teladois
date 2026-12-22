import { test } from 'node:test';
import assert from 'node:assert/strict';
import { formatUntil, planDay } from '../../app/js/format.js';

const at = (h, m = 0) => new Date(2026, 11, 22, h, m).getTime();
const ev = (title, start, end = null, allDay = false) => ({ title, start, end, allDay });
const day = (events) => ({ date: '2026-12-22', events, tasks: [], taskCount: 0 });

test('formatUntil', () => {
  assert.equal(formatUntil(69 * 60_000), 'Em 1 h 9 min');
  assert.equal(formatUntil(120 * 60_000), 'Em 2 h');
  assert.equal(formatUntil(30_000), 'Em 1 min');
});

test('planDay escolhe o próximo, o seguinte, o que está acontecendo e o fim do dia', () => {
  const d = day([ev('Feriado', at(0), null, true), ev('Manhã', at(9), at(10)), ev('Dentista', at(18), at(19)), ev('Treino', at(20, 30))]);
  const p = planDay(d, at(16, 51));
  assert.deepEqual([p.meta, p.title, p.hour, p.after], ['Em 1 h 9 min', 'Dentista', '18:00', 'Depois: 20:30 Treino']);
  assert.equal(p.clockLine, '18:00 Dentista');
  assert.deepEqual(planDay(day([ev('Reunião', at(9), at(11))]), at(10)), { meta: 'Agora', title: 'Reunião', hour: 'até 11:00', after: '', clockLine: '' });
  assert.equal(planDay(day([ev('Feriado', at(0), null, true)]), at(10)).meta, 'Dia inteiro');
  assert.equal(planDay(d, at(23)).title, 'Feriado');
  assert.equal(planDay(day([ev('Manhã', at(9), at(10))]), at(12)).title, 'Nada mais para hoje');
  assert.equal(planDay(day([]), at(12)).title, 'Nada marcado para hoje');
});

test('planDay ignora o dia que já passou', () => {
  assert.equal(planDay(day([ev('Dentista', at(18))]), new Date(2026, 11, 23, 0, 1).getTime()), null);
});
