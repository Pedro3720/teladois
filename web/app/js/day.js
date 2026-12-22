import { formatHour, planDay } from './format.js';

// Meu dia: compromissos e tarefas do Zênite, só leitura. O PC manda; aqui só se desenha.
export function startDay($) {
  let msg = { state: 'loading' };
  const text = (id, value) => { $(id).textContent = value; $(id).hidden = !value; };

  function render() {
    const plan = msg.events ? planDay(msg, Date.now()) : null;
    const notice = msg.state === 'none' ? 'Conecte o Zênite no PC'
      : msg.state === 'stale' ? `Sem conexão com o Zênite${plan ? `, dados de ${formatHour(msg.fetchedAt)}` : ''}` : '';
    text('day-notice', notice);
    $('page-day').classList.toggle('is-empty', !plan);
    text('day-meta', plan?.meta ?? '');
    text('day-title', plan?.title ?? '');
    text('day-hour', plan?.hour ?? '');
    text('day-after', plan?.after ?? '');
    const tasks = plan ? msg.tasks : [];
    $('day-tasks').replaceChildren(...tasks.map((t) => Object.assign(document.createElement('li'), { textContent: t.title })));
    const more = plan ? msg.taskCount - tasks.length : 0;
    text('day-more', more > 0 ? `mais ${more}` : '');
    text('day-no-tasks', plan && !tasks.length ? 'Nenhuma tarefa pendente' : '');
    $('next-event').hidden = !plan?.clockLine;
    $('next-event-text').textContent = plan?.clockLine ?? '';
  }

  render();
  setInterval(render, 1000);
  return {
    onMessage: (next) => { if (next.type === 'day') { msg = next; render(); } },
    onOnline: (online) => { if (!online) { msg = { state: 'loading' }; render(); } },
  };
}
