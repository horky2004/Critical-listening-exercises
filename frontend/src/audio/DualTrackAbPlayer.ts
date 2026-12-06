import { getAudioBuffer } from "./AudioBufferCache";
import { AudioLoadError } from "./audioErrors";
import { fetchAudio } from "./fetchAudio";
import { getAudioContextGeneration, MASTER_GAIN, resumeAudioContext } from "./audioContext";

const FADE_IN = 0.01;
const FADE_OUT = 0.015;
const CROSSFADE = 0.01;

/**
 * Sinkronizirani A/B player za usporedbu izvornog (cached dry asset) i ciljnog
 * procesiranog (no-store AudioToken WAV) zvuka bez klika i bez skoka u poziciji.
 * Koristi ga EX01, EX02, EX04 i EX06.
 */
export class DualTrackAbPlayer {
  private ctx: AudioContext | null = null;
  private dryBuffer: AudioBuffer | null = null;
  private targetBuffer: AudioBuffer | null = null;
  private drySource: AudioBufferSourceNode | null = null;
  private targetSource: AudioBufferSourceNode | null = null;
  private dryGain: GainNode | null = null;
  private targetGain: GainNode | null = null;
  private master: GainNode | null = null;
  private listen: GainNode | null = null;
  private hearDry = false;
  private dryTrimLinear = 1;
  private volume = 0.8;
  private playing = false;
  private lastDryUrl: string | null = null;
  private lastTargetUrl: string | null = null;
  private contextGeneration = 0;

  async load(targetUrl: string, dryUrl?: string | null): Promise<void> {
    this.stop(false);
    this.lastTargetUrl = targetUrl;
    this.lastDryUrl = dryUrl ?? null;

    const ctx = await resumeAudioContext();
    this.ctx = ctx;
    this.contextGeneration = getAudioContextGeneration();

    const targetWork = (async () => {
      const bytes = await fetchAudio(targetUrl);
      try {
        return await ctx.decodeAudioData(bytes.slice(0));
      } catch {
        throw new AudioLoadError("decode");
      }
    })();

    const [targetBuf, dryBuf] = await Promise.all([
      targetWork,
      dryUrl ? getAudioBuffer(dryUrl) : Promise.resolve(null)
    ]);

    this.targetBuffer = targetBuf;
    this.dryBuffer = dryBuf;
  }

  setDryTrimDb(db: number): void {
    this.dryTrimLinear = Math.pow(10, db / 20);
    if (!this.ctx || !this.dryGain || !this.playing) {
      return;
    }
    this.ramp(this.dryGain, this.hearDry ? this.dryTrimLinear : 0, this.ctx.currentTime, 0.01);
  }

  setHearDry(dry: boolean): void {
    this.hearDry = Boolean(dry && this.dryBuffer);
    if (!this.ctx || !this.targetGain || !this.playing) {
      return;
    }

    const now = this.ctx.currentTime;
    this.ramp(this.targetGain, this.hearDry ? 0 : 1, now, CROSSFADE);
    if (this.dryGain) {
      this.ramp(this.dryGain, this.hearDry ? this.dryTrimLinear : 0, now, CROSSFADE);
    }
  }

  setVolume(volume: number): void {
    this.volume = Math.min(1, Math.max(0, volume));
    if (!this.ctx || !this.listen) {
      return;
    }
    this.ramp(this.listen, this.volume, this.ctx.currentTime, 0.02);
  }

  async play(): Promise<void> {
    if (this.lastTargetUrl && this.contextGeneration !== getAudioContextGeneration()) {
      await this.load(this.lastTargetUrl, this.lastDryUrl);
    }
    if (!this.targetBuffer) {
      throw new Error("Audio nije ucitan.");
    }

    const ctx = await resumeAudioContext();
    this.ctx = ctx;
    this.stop(false);

    const master = ctx.createGain();
    const listen = ctx.createGain();
    const targetGain = ctx.createGain();
    targetGain.gain.value = this.hearDry && this.dryBuffer ? 0 : 1;
    targetGain.connect(master);

    let dryGain: GainNode | null = null;
    if (this.dryBuffer) {
      dryGain = ctx.createGain();
      dryGain.gain.value = this.hearDry ? this.dryTrimLinear : 0;
      dryGain.connect(master);
    }

    master.gain.value = 0;
    listen.gain.value = this.volume;
    master.connect(listen);
    listen.connect(ctx.destination);

    const now = ctx.currentTime;
    const targetSource = ctx.createBufferSource();
    targetSource.buffer = this.targetBuffer;
    targetSource.loop = true;
    targetSource.connect(targetGain);
    targetSource.start(now);

    let drySource: AudioBufferSourceNode | null = null;
    if (this.dryBuffer && dryGain) {
      drySource = ctx.createBufferSource();
      drySource.buffer = this.dryBuffer;
      drySource.loop = true;
      drySource.connect(dryGain);
      drySource.start(now);
    }

    master.gain.setValueAtTime(0, now);
    master.gain.linearRampToValueAtTime(MASTER_GAIN, now + FADE_IN);

    this.master = master;
    this.listen = listen;
    this.targetGain = targetGain;
    this.dryGain = dryGain;
    this.targetSource = targetSource;
    this.drySource = drySource;
    this.playing = true;
  }

  stop(fade = true): void {
    const sources = [this.targetSource, this.drySource].filter(
      (s): s is AudioBufferSourceNode => s !== null
    );
    const master = this.master;
    const ctx = this.ctx;
    this.targetSource = null;
    this.drySource = null;
    this.targetGain = null;
    this.dryGain = null;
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
      this.ramp(master, 0, now, FADE_OUT);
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
    this.dryBuffer = null;
    this.targetBuffer = null;
    this.ctx = null;
  }

  private ramp(node: GainNode, target: number, now: number, duration: number): void {
    node.gain.cancelScheduledValues(now);
    node.gain.setValueAtTime(node.gain.value, now);
    node.gain.linearRampToValueAtTime(target, now + duration);
  }
}
