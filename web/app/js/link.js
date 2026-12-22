import { reconnectDelay } from './format.js';

// WebSocket do TelaDois.exe, com reconexão. As páginas só recebem as mensagens.
export function startLink({ url, onOnline, onMessage }) {
  let socket = null;
  let attempt = 0;
  const connect = () => {
    socket = new WebSocket(url);
    socket.addEventListener('open', () => { attempt = 0; onOnline(true); });
    socket.addEventListener('message', (event) => {
      let msg;
      try { msg = JSON.parse(event.data); } catch { return; }
      if (msg) onMessage(msg);
    });
    socket.addEventListener('close', () => { onOnline(false); setTimeout(connect, reconnectDelay(attempt++)); });
  };
  connect();
  return { send: (msg) => { if (socket?.readyState === WebSocket.OPEN) socket.send(JSON.stringify(msg)); } };
}
