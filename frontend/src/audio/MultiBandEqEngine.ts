import { getAudioBuffer } from "./AudioBufferCache";
import { getAudioContextGeneration, MASTER_GAIN, resumeAudioContext } from "./audioContext";
import type { EqFilterSpec } from "./peakingResponse";

const FADE_IN = 0.01;
const FADE_OUT = 0.015;
const CROSSFADE = 0.012;
const MAX_SLOTS = 6;

export type EqMatchListenMode = "target" | "student" | "dry";

/**
 * Klijentski 3-smjerni player za EX05 (EQ Match) nad jednim cacheiranim AudioBufferom:
 * - "target": izvorni (dry) buffer kroz ciljni lanac Web Audio BiquadFilterNode-ova
 * - "student": izvorni (dry) buffer kroz studentov lanac Web Audio BiquadFilterNode-ova
 * - "dry": izvorni (dry) buffer bez EQ obrade
 * Sva tri puta dijele istu referentnu glasnocu (dryTrimLinear) za 1:1 paritet bez klipinga.
 */
export class MultiBandEqEngine {
  private ctx: AudioContext | null = null;
  private dryBuffer: AudioBuffer | null = null;
  private source: AudioBufferSourceNode | null = null;
  private targetFilters: BiquadFilterNode[] = [];
  private studentFilters: BiquadFilterNode[] = [];
  private targetGain: GainNode | null = null;
  private studentGain: GainNode | null = null;
  private dryGain: GainNode | null = null;
  private master: GainNode | null = null;
  private listen: GainNode | null = null;
  private mode: EqMatchListenMode = "target";
  private targetSpecs: EqFilterSpec[] = [];
  private studentSpecs: EqFilterSpec[] = [];
  private dryTrimLinear = 10 ** (-6 / 20);
  private volume = 0.8;
  private playing = false;
  private lastUrl: string | null = null;
  private contextGeneration = 0;

  async load(assetUrl: string): Promise<void> {
    this.stop(false);
    this.lastUrl = assetUrl;

    const ctx = await resumeAudioContext();
    this.ctx = ctx;
    this.contextGeneration = getAudioContextGeneration();
    this.dryBuffer = await getAudioBuffer(assetUrl);
  }

  setTargetFilters(specs: readonly EqFilterSpec[]): void {
    this.targetSpecs = specs.slice(0, MAX_SLOTS).map((s) => ({ ...s }));
    if (!this.ctx || this.targetFilters.length === 0) {
      return;
    }
    this.applySpecs(this.targetFilters, this.targetSpecs, this.ctx.currentTime, true);
  }

  setFilters(specs: readonly EqFilterSpec[]): void {
    this.studentSpecs = specs.slice(0, MAX_SLOTS).map((s) => ({ ...s }));
    if (!this.ctx || this.studentFilters.length === 0) {
      return;
    }
    this.applySpecs(this.studentFilters, this.studentSpecs, this.ctx.currentTime, false);
  }

  setDryTrimDb(db: number): void {
    this.dryTrimLinear = 10 ** (db / 20);
    if (!this.ctx || !this.playing || !this.targetGain || !this.studentGain || !this.dryGain) {
      return;
    }
    const now = this.ctx.currentTime;
    this.ramp(this.targetGain, this.mode === "target" ? this.dryTrimLinear : 0, now, 0.01);
    this.ramp(this.studentGain, this.mode === "student" ? this.dryTrimLinear : 0, now, 0.01);
    this.ramp(this.dryGain, this.mode === "dry" ? this.dryTrimLinear : 0, now, 0.01);
  }

  setMode(mode: EqMatchListenMode): void {
    this.mode = mode;
    if (!this.ctx || !this.playing || !this.targetGain || !this.studentGain || !this.dryGain) {
      return;
    }
    const now = this.ctx.currentTime;
    this.ramp(this.targetGain, mode === "target" ? this.dryTrimLinear : 0, now, CROSSFADE);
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
    if (this.lastUrl && this.contextGeneration !== getAudioContextGeneration()) {
      await this.load(this.lastUrl);
    }
    if (!this.dryBuffer) {
      throw new Error("Audio nije učitan.");
    }

    const ctx = await resumeAudioContext();
    this.ctx = ctx;
    this.stop(false);

    const master = ctx.createGain();
    const listen = ctx.createGain();
    const targetGain = ctx.createGain();
    const studentGain = ctx.createGain();
    const dryGain = ctx.createGain();

    targetGain.gain.value = this.mode === "target" ? this.dryTrimLinear : 0;
    studentGain.gain.value = this.mode === "student" ? this.dryTrimLinear : 0;
    dryGain.gain.value = this.mode === "dry" ? this.dryTrimLinear : 0;

    targetGain.connect(master);
    studentGain.connect(master);
    dryGain.connect(master);

    master.gain.value = 0;
    listen.gain.value = this.volume;
    master.connect(listen);
    listen.connect(ctx.destination);

    const targetFilters = this.createFilterChain(ctx, targetGain);
    const studentFilters = this.createFilterChain(ctx, studentGain);

    this.targetFilters = targetFilters;
    this.studentFilters = studentFilters;

    const now = ctx.currentTime;
    this.applySpecs(targetFilters, this.targetSpecs, now, true);
    this.applySpecs(studentFilters, this.studentSpecs, now, true);

    const source = ctx.createBufferSource();
    source.buffer = this.dryBuffer;
    source.loop = true;
    source.connect(targetFilters[0]);
    source.connect(studentFilters[0]);
    source.connect(dryGain);
    source.start(now);

    master.gain.setValueAtTime(0, now);
    master.gain.linearRampToValueAtTime(MASTER_GAIN, now + FADE_IN);

    this.master = master;
    this.listen = listen;
    this.targetGain = targetGain;
    this.studentGain = studentGain;
    this.dryGain = dryGain;
    this.source = source;
    this.playing = true;
  }

  stop(fade = true): void {
    const source = this.source;
    const master = this.master;
    const ctx = this.ctx;
    this.source = null;
    this.targetGain = null;
    this.studentGain = null;
    this.dryGain = null;
    this.targetFilters = [];
    this.studentFilters = [];
    this.master = null;
    this.listen = null;
    this.playing = false;

    if (!source || !ctx) {
      return;
    }

    const disconnect = () => {
      try {
        source.disconnect();
      } catch {
        /* already disconnected */
      }
    };

    if (fade && master) {
      const now = ctx.currentTime;
      this.ramp(master, 0, now, FADE_OUT);
      source.onended = disconnect;
      source.stop(now + FADE_OUT);
      return;
    }

    try {
      source.stop();
    } catch {
      /* already stopped */
    }
    disconnect();
  }

  dispose(): void {
    this.stop(false);
    this.dryBuffer = null;
    this.ctx = null;
  }

  private createFilterChain(ctx: AudioContext, destination: AudioNode): BiquadFilterNode[] {
    const chain: BiquadFilterNode[] = [];
    for (let i = 0; i < MAX_SLOTS; i++) {
      const node = ctx.createBiquadFilter();
      node.type = "peaking";
      node.frequency.value = 1000;
      node.gain.value = 0;
      node.Q.value = 1;
      if (i > 0) {
        chain[i - 1].connect(node);
      }
      chain.push(node);
    }
    chain[chain.length - 1].connect(destination);
    return chain;
  }

  private applySpecs(
    chain: BiquadFilterNode[],
    specs: readonly EqFilterSpec[],
    now: number,
    immediate: boolean
  ): void {
    const tc = 0.015;
    for (let i = 0; i < chain.length; i++) {
      const node = chain[i];
      const spec = specs[i];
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
