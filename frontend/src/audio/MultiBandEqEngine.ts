import { getAudioBuffer } from "./AudioBufferCache";
import { AudioLoadError } from "./audioErrors";
import { fetchAudio } from "./fetchAudio";
import { getAudioContextGeneration, MASTER_GAIN, resumeAudioContext } from "./audioContext";
import type { EqFilterSpec } from "./peakingResponse";

const FADE_IN = 0.01;
const FADE_OUT = 0.015;
const CROSSFADE = 0.012;
const MAX_SLOTS = 6;

export type EqMatchListenMode = "target" | "student" | "dry";

/**
 * Sinkronizirani 3-smjerni player za EX05 (EQ Match):
 * - "target": serverski renderirani ciljni AudioToken WAV
 * - "student": izvorni (dry) buffer kroz N serijskih Web Audio BiquadFilterNode-ova
 * - "dry": izvorni (dry) buffer bez EQ obrade
 */
export class MultiBandEqEngine {
  private ctx: AudioContext | null = null;
  private dryBuffer: AudioBuffer | null = null;
  private targetBuffer: AudioBuffer | null = null;
  private drySource: AudioBufferSourceNode | null = null;
  private targetSource: AudioBufferSourceNode | null = null;
  private filters: BiquadFilterNode[] = [];
  private targetGain: GainNode | null = null;
  private studentGain: GainNode | null = null;
  private dryGain: GainNode | null = null;
  private master: GainNode | null = null;
  private listen: GainNode | null = null;
  private mode: EqMatchListenMode = "target";
  private specs: EqFilterSpec[] = [];
  private dryTrimLinear = 1;
  private volume = 0.8;
  private playing = false;
  private lastTargetUrl: string | null = null;
  private lastDryUrl: string | null = null;
  private contextGeneration = 0;

  async load(targetUrl: string, dryUrl: string): Promise<void> {
    this.stop(false);
    this.lastTargetUrl = targetUrl;
    this.lastDryUrl = dryUrl;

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

    const [targetBuf, dryBuf] = await Promise.all([targetWork, getAudioBuffer(dryUrl)]);
    this.targetBuffer = targetBuf;
    this.dryBuffer = dryBuf;
  }

  setFilters(specs: readonly EqFilterSpec[]): void {
    this.specs = specs.slice(0, MAX_SLOTS).map((s) => ({ ...s }));
    if (!this.ctx || this.filters.length === 0) {
      return;
    }
    this.applySpecs(this.ctx.currentTime);
  }

  setDryTrimDb(db: number): void {
    this.dryTrimLinear = 10 ** (db / 20);
    if (!this.ctx || !this.playing || !this.studentGain || !this.dryGain) {
      return;
    }
    const now = this.ctx.currentTime;
    this.ramp(this.studentGain, this.mode === "student" ? this.dryTrimLinear : 0, now, 0.01);
    this.ramp(this.dryGain, this.mode === "dry" ? this.dryTrimLinear : 0, now, 0.01);
  }

  setMode(mode: EqMatchListenMode): void {
    this.mode = mode;
    if (!this.ctx || !this.playing || !this.targetGain || !this.studentGain || !this.dryGain) {
      return;
    }
    const now = this.ctx.currentTime;
    this.ramp(this.targetGain, mode === "target" ? 1 : 0, now, CROSSFADE);
    this.ramp(this.studentGain, mode === "student" ? this.dryTrimLinear : 0, now, CROSSFADE);
    this.ramp(this.dryGain, mode === "dry" ? this.dryTrimLinear : 0, now, CROSSFADE);
  }

  setVolume(volume: number): void {
    this.volume = Math.min(1, Math.max(0, volume));
    if (!this.ctx || !this.listen) {
      return;
    }
    this.ramp(this.listen, this.volume, this.ctx.currentTime, 0.02);
  }

  async play(): Promise<void> {
    if (this.lastTargetUrl && this.lastDryUrl && this.contextGeneration !== getAudioContextGeneration()) {
      await this.load(this.lastTargetUrl, this.lastDryUrl);
    }
    if (!this.targetBuffer || !this.dryBuffer) {
      throw new Error("Audio nije ucitan.");
    }

    const ctx = await resumeAudioContext();
    this.ctx = ctx;
    this.stop(false);

    const master = ctx.createGain();
    const listen = ctx.createGain();
    const targetGain = ctx.createGain();
    const studentGain = ctx.createGain();
    const dryGain = ctx.createGain();

    targetGain.gain.value = this.mode === "target" ? 1 : 0;
    studentGain.gain.value = this.mode === "student" ? this.dryTrimLinear : 0;
    dryGain.gain.value = this.mode === "dry" ? this.dryTrimLinear : 0;

    targetGain.connect(master);
    studentGain.connect(master);
    dryGain.connect(master);

    master.gain.value = 0;
    listen.gain.value = this.volume;
    master.connect(listen);
    listen.connect(ctx.destination);

    const filters: BiquadFilterNode[] = [];
    for (let i = 0; i < MAX_SLOTS; i++) {
      const node = ctx.createBiquadFilter();
      node.type = "peaking";
      node.frequency.value = 1000;
      node.gain.value = 0;
      node.Q.value = 1;
      if (i > 0) {
        filters[i - 1].connect(node);
      }
      filters.push(node);
    }
    filters[filters.length - 1].connect(studentGain);

    this.filters = filters;
    const now = ctx.currentTime;
    this.applySpecs(now, true);

    const targetSource = ctx.createBufferSource();
    targetSource.buffer = this.targetBuffer;
    targetSource.loop = true;
    targetSource.connect(targetGain);

    const drySource = ctx.createBufferSource();
    drySource.buffer = this.dryBuffer;
    drySource.loop = true;
    drySource.connect(filters[0]);
    drySource.connect(dryGain);

    targetSource.start(now);
    drySource.start(now);

    master.gain.setValueAtTime(0, now);
    master.gain.linearRampToValueAtTime(MASTER_GAIN, now + FADE_IN);

    this.master = master;
    this.listen = listen;
    this.targetGain = targetGain;
    this.studentGain = studentGain;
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
    this.studentGain = null;
    this.dryGain = null;
    this.filters = [];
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

  private applySpecs(now: number, immediate = false): void {
    const tc = 0.015;
    for (let i = 0; i < this.filters.length; i++) {
      const node = this.filters[i];
      const spec = this.specs[i];
      if (!spec) {
        if (node.type !== "peaking") {
          node.type = "peaking";
        }
        if (immediate) {
          node.frequency.setValueAtTime(1000, now);
          node.gain.setValueAtTime(0, now);
          node.Q.setValueAtTime(1, now);
        } else {
          node.gain.setTargetAtTime(0, now, tc);
        }
        continue;
      }

      if (node.type !== spec.type) {
        node.type = spec.type;
      }

      const nyquist = (this.ctx?.sampleRate ?? 48000) / 2 - 1;
      const freq = Math.min(Math.max(spec.frequencyHz, 20), nyquist);
      // CRITICAL: Web Audio highpass/lowpass interpret Q in dB: linearQ = 10^(Q_dB/20)
      const webAudioQ =
        spec.type === "highpass" || spec.type === "lowpass"
          ? 20 * Math.log10(Math.max(spec.q, 0.05))
          : Math.max(spec.q, 0.05);
      const gainDb = spec.type === "highpass" || spec.type === "lowpass" ? 0 : spec.gainDb;

      if (immediate) {
        node.frequency.setValueAtTime(freq, now);
        node.Q.setValueAtTime(webAudioQ, now);
        node.gain.setValueAtTime(gainDb, now);
      } else {
        node.frequency.setTargetAtTime(freq, now, tc);
        node.Q.setTargetAtTime(webAudioQ, now, tc);
        node.gain.setTargetAtTime(gainDb, now, tc);
      }
    }
  }

  private ramp(node: GainNode, target: number, now: number, duration: number): void {
    node.gain.cancelScheduledValues(now);
    node.gain.setValueAtTime(node.gain.value, now);
    node.gain.linearRampToValueAtTime(target, now + duration);
  }
}
