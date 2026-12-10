import { getAudioBuffer } from "./AudioBufferCache";
import { getAudioContextGeneration, MASTER_GAIN, resumeAudioContext } from "./audioContext";

const FADE_IN = 0.01;
const FADE_OUT = 0.015;
const SUMMING_HEADROOM_DB = -12.0;
const SUMMING_HEADROOM_LINEAR = 10 ** (SUMMING_HEADROOM_DB / 20);

export type StemInput = {
  role: string;
  url: string;
};

/**
 * Vremenski sinkronizirani 4-kanalni stem mikser za EX08 (Rough Mix Memory).
 * Svi stemovi ucitavaju se iz AudioBufferCache, startaju na istom ctx.currentTime
 * i sumiraju se kroz -12 dB headroom sabirnicu (-20*log10(4)) bez klipinga.
 */
export class StemMixerEngine {
  private ctx: AudioContext | null = null;
  private buffers = new Map<string, AudioBuffer>();
  private sources: AudioBufferSourceNode[] = [];
  private stemGains = new Map<string, GainNode>();
  private stemAnalysers = new Map<string, AnalyserNode>();
  private meterBuffer = new Float32Array(256);
  private master: GainNode | null = null;
  private listen: GainNode | null = null;
  private gainsDb = new Map<string, number>();
  private muted = new Set<string>();
  private soloRole: string | null = null;
  private volume = 0.8;
  private playing = false;
  private lastStems: StemInput[] = [];
  private contextGeneration = 0;

  async load(stems: readonly StemInput[]): Promise<void> {
    this.stop(false);
    this.lastStems = stems.map((s) => ({ ...s }));

    const ctx = await resumeAudioContext();
    this.ctx = ctx;
    this.contextGeneration = getAudioContextGeneration();

    const loaded = await Promise.all(
      stems.map(async (s) => [s.role, await getAudioBuffer(s.url)] as const)
    );

    const sampleRates = new Set(loaded.map(([, buf]) => buf.sampleRate));
    if (sampleRates.size > 1) {
      throw new Error("Stemovi nemaju usklađen sample rate.");
    }

    this.buffers.clear();
    for (const [role, buf] of loaded) {
      this.buffers.set(role, buf);
      if (!this.gainsDb.has(role)) {
        this.gainsDb.set(role, 0);
      }
    }
  }

  setGains(gainsDb: Record<string, number>, muted?: ReadonlySet<string>, soloRole?: string | null): void {
    for (const [role, db] of Object.entries(gainsDb)) {
      this.gainsDb.set(role, db);
    }
    if (muted !== undefined) {
      this.muted = new Set(muted);
    }
    if (soloRole !== undefined) {
      this.soloRole = soloRole;
    }
    this.applyEffectiveGains();
  }

  setVolume(volume: number): void {
    this.volume = Math.min(1, Math.max(0, volume));
    if (!this.ctx || !this.listen) {
      return;
    }
    this.listen.gain.setTargetAtTime(this.volume, this.ctx.currentTime, 0.015);
  }

  async play(): Promise<void> {
    if (this.lastStems.length > 0 && this.contextGeneration !== getAudioContextGeneration()) {
      await this.load(this.lastStems);
    }
    if (this.buffers.size === 0) {
      throw new Error("Stemovi nisu učitani.");
    }

    const ctx = await resumeAudioContext();
    this.ctx = ctx;
    this.stop(false);

    const master = ctx.createGain();
    const headroom = ctx.createGain();
    const listen = ctx.createGain();

    headroom.gain.value = SUMMING_HEADROOM_LINEAR;
    master.gain.value = 0;
    listen.gain.value = this.volume;

    headroom.connect(master);
    master.connect(listen);
    listen.connect(ctx.destination);

    const now = ctx.currentTime;
    const sources: AudioBufferSourceNode[] = [];
    const stemGains = new Map<string, GainNode>();
    const stemAnalysers = new Map<string, AnalyserNode>();

    for (const [role, buffer] of this.buffers.entries()) {
      const gain = ctx.createGain();
      gain.gain.value = this.effectiveLinearGain(role);
      gain.connect(headroom);
      stemGains.set(role, gain);

      const analyser = ctx.createAnalyser();
      analyser.fftSize = 256;
      analyser.smoothingTimeConstant = 0;
      gain.connect(analyser);
      stemAnalysers.set(role, analyser);

      const source = ctx.createBufferSource();
      source.buffer = buffer;
      source.loop = true;
      source.connect(gain);
      sources.push(source);
    }

    for (const source of sources) {
      source.start(now);
    }

    master.gain.setValueAtTime(0, now);
    master.gain.linearRampToValueAtTime(MASTER_GAIN, now + FADE_IN);

    this.sources = sources;
    this.stemGains = stemGains;
    this.stemAnalysers = stemAnalysers;
    this.master = master;
    this.listen = listen;
    this.playing = true;
  }

  getStemPeaks(): Record<string, number> {
    const peaks: Record<string, number> = {};
    if (!this.playing) {
      return peaks;
    }

    const buf = this.meterBuffer;
    for (const [role, analyser] of this.stemAnalysers.entries()) {
      analyser.getFloatTimeDomainData(buf);
      let maxAbs = 0;
      for (let i = 0; i < buf.length; i++) {
        const v = Math.abs(buf[i]);
        if (v > maxAbs) {
          maxAbs = v;
        }
      }
      if (maxAbs <= 1e-5) {
        peaks[role] = 0;
      } else {
        const db = 20 * Math.log10(maxAbs);
        // Map -48 dBFS .. 0 dBFS into [0, 1]
        peaks[role] = Math.min(1, Math.max(0, (db + 48) / 48));
      }
    }
    return peaks;
  }

  stop(fade = true): void {
    const sources = this.sources;
    const master = this.master;
    const ctx = this.ctx;
    this.sources = [];
    this.stemGains.clear();
    this.stemAnalysers.clear();
    this.master = null;
    this.listen = null;
    this.playing = false;

    if (sources.length === 0 || !ctx) {
      return;
    }

    const disconnect = () => {
      for (const s of sources) {
        try {
          s.disconnect();
        } catch {
          /* already disconnected */
        }
      }
    };

    if (fade && master) {
      const now = ctx.currentTime;
      master.gain.setValueAtTime(master.gain.value, now);
      master.gain.linearRampToValueAtTime(0, now + FADE_OUT);
      for (const s of sources) {
        s.onended = disconnect;
        s.stop(now + FADE_OUT);
      }
      return;
    }

    for (const s of sources) {
      try {
        s.stop();
      } catch {
        /* already stopped */
      }
    }
    disconnect();
  }

  dispose(): void {
    this.stop(false);
    this.buffers.clear();
    this.ctx = null;
  }

  private effectiveLinearGain(role: string): number {
    if (this.soloRole && this.soloRole !== role) {
      return 0;
    }
    if (this.muted.has(role)) {
      return 0;
    }
    const db = this.gainsDb.get(role) ?? 0;
    return 10 ** (db / 20);
  }

  private applyEffectiveGains(): void {
    if (!this.ctx || !this.playing) {
      return;
    }
    const now = this.ctx.currentTime;
    for (const [role, node] of this.stemGains.entries()) {
      node.gain.setTargetAtTime(this.effectiveLinearGain(role), now, 0.012);
    }
  }
}
