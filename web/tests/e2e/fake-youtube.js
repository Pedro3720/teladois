// YT.Player de mentira, movido pelo relógio: um salto deixa o vídeo parado por 0,8 s, como nos celulares.
function install() {
  const RATES = [0.25, 0.5, 0.75, 1, 1.25, 1.5, 1.75, 2];
  const yt = window.__yt = { players: [], seeks: [], error: null, never: false, duration: 3000 };
  class Player {
    constructor(slot, { videoId, playerVars, events }) {
      Object.assign(this, { videoId, playerVars, events, state: -1, at: playerVars.start, since: 0, rate: 1, muted: playerVars.mute === 1, dead: false });
      this.frame = document.createElement('iframe');
      this.frame.width = 640; this.frame.height = 360;
      slot.replaceWith(this.frame);
      yt.players.push(this);
      setTimeout(() => {
        if (this.dead) return;
        events.onReady({ target: this });
        if (yt.error) setTimeout(() => events.onError({ data: yt.error }), 50);
        else if (!yt.never) this.playVideo();
      }, 100);
    }
    move(state) { this.at = this.getCurrentTime(); this.since = Date.now(); this.state = state; }
    getCurrentTime() { return this.state === 1 ? this.at + ((Date.now() - this.since) / 1000) * this.rate : this.at; }
    getPlayerState() { return this.state; }
    getDuration() { return yt.duration; }
    getPlaybackRate() { return this.rate; }
    setPlaybackRate(r) { if (RATES.includes(r)) { this.move(this.state); this.rate = r; } }
    isMuted() { return this.muted; }
    mute() { this.muted = true; }
    playVideo() { if (!yt.never && this.state !== 1) this.later(1, 200); }
    pauseVideo() { clearTimeout(this.timer); this.move(2); }
    seekTo(s) { const after = this.state === 2 ? 2 : 1; yt.seeks.push(s); this.move(3); this.at = s; this.later(after, 800); }
    later(state, ms) { clearTimeout(this.timer); this.move(3); this.timer = setTimeout(() => this.move(state), ms); }
    destroy() { this.dead = true; clearTimeout(this.timer); this.frame.remove(); }
  }
  window.YT = { Player };
  window.onYouTubeIframeAPIReady();
}

export async function fakeYouTube(page, setup = {}) {
  await page.route('https://www.youtube.com/**', (route) => route.fulfill({
    contentType: 'text/javascript', body: `(${install})(); Object.assign(window.__yt, ${JSON.stringify(setup)});`,
  }));
}
