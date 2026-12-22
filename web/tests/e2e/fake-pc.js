import { WebSocketServer } from 'ws';

// PC de mentira: manda hello e o último estado a cada conexão, guarda os comandos recebidos.
export async function startFakePc() {
  const wss = new WebSocketServer({ host: '127.0.0.1', port: 0 });
  await new Promise((resolve) => wss.once('listening', resolve));
  const sockets = new Set();
  const fake = {
    url: `ws://127.0.0.1:${wss.address().port}/ws`,
    received: [],
    state: null,
    day: null,
    video: null,
    connections: () => sockets.size,
    send(msg) {
      fake.state = msg;
      for (const s of sockets) s.send(JSON.stringify(msg));
    },
    sendDay(msg) {
      fake.day = msg;
      for (const s of sockets) s.send(JSON.stringify(msg));
    },
    sendVideo(msg) {
      fake.video = msg;
      for (const s of sockets) s.send(JSON.stringify(msg));
    },
    dropAll() { for (const s of sockets) s.terminate(); },
    close: () => new Promise((resolve) => { for (const s of sockets) s.terminate(); wss.close(() => resolve()); }),
  };
  wss.on('connection', (ws) => {
    sockets.add(ws);
    ws.on('message', (data) => fake.received.push(JSON.parse(String(data))));
    ws.on('close', () => sockets.delete(ws));
    ws.send(JSON.stringify({ type: 'hello', version: 1 }));
    if (fake.state) ws.send(JSON.stringify(fake.state));
    if (fake.day) ws.send(JSON.stringify(fake.day));
    if (fake.video) ws.send(JSON.stringify(fake.video));
  });
  return fake;
}

export const playing = (extra = {}) => ({
  type: 'media', state: 'playing', title: 'Maré Alta', artist: 'Trio Litoral', app: 'Spotify',
  positionMs: 97_000, durationMs: 214_000, canSeek: true, coverId: '', sentAt: Date.now(), ...extra,
});
