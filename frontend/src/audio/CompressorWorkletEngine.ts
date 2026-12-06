import { getAudioBuffer } from "./AudioBufferCache";
import { AudioLoadError } from "./audioErrors";
import { fetchAudio } from "./fetchAudio";
import { getAudioContextGeneration, MASTER_GAIN, resumeAudioContext } from "./audioContext";
import type { CompressorParams } from "./compressorMath";

const FADE_IN = 0.01;
const FADE_OUT = 0.015;
const CROSSFADE = 0.012;
const WORKLET_URL = "/worklets/compressor-processor.js";

const loadedContexts = new WeakSet<AudioContext>();

export type CompMatchListenMode = "target" | "student" | "dry";

/**
 * Sinkronizirani 3-smjerni player za EX07 (Compression Match) koristeći deterministički
 * AudioWorkletProcessor ("cll-compressor") s 1:1 paritetom prema C# backend DSP-u.
 */
export class CompressorWorkletEngine {
  private ctx: AudioContext | null = null;
  private dryBuffer: AudioBuffer | null = null;
  private targetBuffer: AudioBuffer | null = null;
  private drySource: AudioBufferSourceNode | null = null;
  private targetSource: AudioBufferSourceNode | null = null;
  private worklet: AudioWorkletNode | null = null;
  private targetGain: GainNode | null = null;
  private studentGain: GainNode | null = null;
  private dryGain: GainNode | null = null;
  private master: GainNode | null = null;
  private listen: GainNode | null = null;
  private mode: CompMatchListenMode = "target";
  private params: CompressorParams = {
    ratio: 4,
    attackMs: 10,
    releaseMs: 150,
    thresholdDb: -18,
    kneeDb: 3,
    outputGainDb: 0
  };
  private volume = 0.8;
  private playing = false;
  private lastTargetUrl: string | null = null;
  private lastDryUrl: string | null = null;
  private contextGeneration = 0;
  private onGrDb: ((grDb: number) => void) | null = null;

  setGrListener(cb: ((grDb: number) => void) | null): void {
    this.onGrDb = cb;
  }

  async load(targetUrl: string, dryUrl: string): Promise<void> {
    this.stop(false);
    this.lastTargetUrl = targetUrl;
    this.lastDryUrl = dryUrl;

    const ctx = await resumeAudioContext();
    this.ctx = ctx;
    this.contextGeneration = getAudioContextGeneration();

    if (!ctx.audioWorklet) {
      throw new Error("Preglednik ne podržava AudioWorklet (potreban HTTPS ili localhost).");
    }

    if (!loadedContexts.has(ctx)) {
      await ctx.audioWorklet.addModule(WORKLET_URL);
      loadedContexts.add(ctx);
    }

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

  setParams(params: CompressorParams): void {
    this.params = { ...params };
    if (!this.ctx || !this.worklet) {
      return;
    }
    this.applyParams(this.ctx.currentTime);
  }

  setMode(mode: CompMatchListenMode): void {
    this.mode = mode;
    if (!this.ctx || !this.playing || !this.targetGain || !this.studentGain || !this.dryGain) {
      return;
    }
    const now = this.ctx.currentTime;
    this.ramp(this.targetGain, mode === "target" ? 1 : 0, now, CROSSFADE);
    this.ramp(this.studentGain, mode === "student" ? 1 : 0, now, CROSSFADE);
    this.ramp(this.dryGain, mode === "dry" ? 1 : 0, now, CROSSFADE);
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

    if (!loadedContexts.has(ctx)) {
      await ctx.audioWorklet.addModule(WORKLET_URL);
      loadedContexts.add(ctx);
    }

    const master = ctx.createGain();
    const listen = ctx.createGain();
    const targetGain = ctx.createGain();
    const studentGain = ctx.createGain();
    const dryGain = ctx.createGain();

    targetGain.gain.value = this.mode === "target" ? 1 : 0;
    studentGain.gain.value = this.mode === "student" ? 1 : 0;
    dryGain.gain.value = this.mode === "dry" ? 1 : 0;

    targetGain.connect(master);
    studentGain.connect(master);
    dryGain.connect(master);

    master.gain.value = 0;
    listen.gain.value = this.volume;
    master.connect(listen);
    listen.connect(ctx.destination);

    const worklet = new AudioWorkletNode(ctx, "cll-compressor", {
      numberOfInputs: 1,
      numberOfOutputs: 1,
      outputChannelCount: [2]
    });
    worklet.port.onmessage = (event: MessageEvent<{ grDb?: number }>) => {
      if (typeof event.data?.grDb === "number") {
        this.onGrDb?.(event.data.grDb);
      }
    };
    worklet.connect(studentGain);

    this.worklet = worklet;
    const now = ctx.currentTime;
    this.applyParams(now);

    const targetSource = ctx.createBufferSource();
    targetSource.buffer = this.targetBuffer;
    targetSource.loop = true;
    targetSource.connect(targetGain);

    const drySource = ctx.createBufferSource();
    drySource.buffer = this.dryBuffer;
    drySource.loop = true;
    drySource.connect(worklet);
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
    const worklet = this.worklet;
    const master = this.master;
    const ctx = this.ctx;
    this.targetSource = null;
    this.drySource = null;
    this.worklet = null;
    this.targetGain = null;
    this.studentGain = null;
    this.dryGain = null;
    this.master = null;
    this.listen = null;
    this.playing = false;
    this.onGrDb?.(0);

    if (worklet) {
      worklet.port.onmessage = null;
    }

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
      try {
        worklet?.disconnect();
      } catch {
        /* already disconnected */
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
    this.onGrDb = null;
  }

  private applyParams(now: number): void {
    if (!this.worklet) {
      return;
    }
    const map = this.worklet.parameters;
    const setParam = (name: string, value: number) => {
      const p = map.get(name);
      if (!p) return;
      p.cancelScheduledValues(now);
      p.setValueAtTime(value, now);
    };
    setParam("ratio", this.params.ratio);
    setParam("attackMs", this.params.attackMs);
    setParam("releaseMs", this.params.releaseMs);
    setParam("thresholdDb", this.params.thresholdDb);
    setParam("kneeDb", this.params.kneeDb);
    setParam("outputGainDb", this.params.outputGainDb);
  }

  private ramp(node: GainNode, target: number, now: number, duration: number): void {
    node.gain.cancelScheduledValues(now);
    node.gain.setValueAtTime(node.gain.value, now);
    node.gain.linearRampToValueAtTime(target, now + duration);
  }
}
