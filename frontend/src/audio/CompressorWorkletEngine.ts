import { getAudioBuffer } from "./AudioBufferCache";
import { getAudioContextGeneration, MASTER_GAIN, resumeAudioContext } from "./audioContext";
import {
  analyzeBufferPeaks,
  thresholdForTargetGr,
  type CompressorParams,
  type PeakLevelAnalysis
} from "./compressorMath";

const FADE_IN = 0.01;
const FADE_OUT = 0.015;
const CROSSFADE = 0.012;
const PROCESSOR_NAME = "cll-compressor-v3";
const WORKLET_URL = "/worklets/compressor-processor.js?v=auto-threshold-2";

const loadedModuleByContext = new WeakMap<AudioContext, string>();

async function ensureCompressorWorklet(ctx: AudioContext): Promise<void> {
  if (loadedModuleByContext.get(ctx) === WORKLET_URL) {
    return;
  }
  try {
    await ctx.audioWorklet.addModule(WORKLET_URL);
  } catch {
    // Processor may already be registered on this AudioContext (HMR / ponovni load).
  }
  loadedModuleByContext.set(ctx, WORKLET_URL);
}

export type CompMatchListenMode = "target" | "student" | "dry";

/**
 * Klijentski 3-smjerni player za EX07 (Parametri kompresora) nad jednim cacheiranim AudioBufferom:
 * - "target": paralelni AudioWorkletNode s ciljnim postavkama
 * - "student": paralelni AudioWorkletNode sa studentovim postavkama + GR meter
 * - "dry": izvorni nekompresirani signal
 * Garantira 100% DSP paritet i trenutne prijelaze bez ikakvog serverskog renderiranja.
 */
export class CompressorWorkletEngine {
  private ctx: AudioContext | null = null;
  private dryBuffer: AudioBuffer | null = null;
  private source: AudioBufferSourceNode | null = null;
  private targetWorklet: AudioWorkletNode | null = null;
  private studentWorklet: AudioWorkletNode | null = null;
  private targetGain: GainNode | null = null;
  private studentGain: GainNode | null = null;
  private dryGain: GainNode | null = null;
  private master: GainNode | null = null;
  private listen: GainNode | null = null;
  private mode: CompMatchListenMode = "target";
  private targetParams: CompressorParams = {
    ratio: 4,
    attackMs: 10,
    releaseMs: 100,
    thresholdDb: -18,
    kneeDb: 3,
    outputGainDb: 0
  };
  private studentParams: CompressorParams = {
    ratio: 4,
    attackMs: 10,
    releaseMs: 100,
    thresholdDb: -18,
    kneeDb: 3,
    outputGainDb: 0
  };
  private volume = 0.8;
  private playing = false;
  private lastUrl: string | null = null;
  private contextGeneration = 0;
  private onGrDb: ((grDb: number, thresholdDb?: number) => void) | null = null;
  private analysis: PeakLevelAnalysis | null = null;

  setGrListener(cb: ((grDb: number, thresholdDb?: number) => void) | null): void {
    this.onGrDb = cb;
  }

  async load(assetUrl: string): Promise<void> {
    this.stop(false);
    this.analysis = null;
    this.lastUrl = assetUrl;

    const ctx = await resumeAudioContext();
    this.ctx = ctx;
    this.contextGeneration = getAudioContextGeneration();

    if (!ctx.audioWorklet) {
      throw new Error("Preglednik ne podržava AudioWorklet (potreban HTTPS ili localhost).");
    }

    await ensureCompressorWorklet(ctx);

    this.dryBuffer = await getAudioBuffer(assetUrl);
    this.analysis = analyzeBufferPeaks(this.dryBuffer);
    this.targetParams = this.withAutoThreshold({ ...this.targetParams, outputGainDb: 0 });
    this.studentParams = this.withAutoThreshold(this.studentParams);
  }

  setTargetParams(params: CompressorParams): CompressorParams {
    this.targetParams = this.withAutoThreshold({ ...params, outputGainDb: 0 });
    if (this.ctx && this.targetWorklet) {
      this.applyParams(this.targetWorklet, this.targetParams, this.ctx.currentTime);
    }
    return this.targetParams;
  }

  setParams(params: CompressorParams): CompressorParams {
    this.studentParams = this.withAutoThreshold(params);
    if (this.ctx && this.studentWorklet) {
      this.applyParams(this.studentWorklet, this.studentParams, this.ctx.currentTime);
    }
    return this.studentParams;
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
    if (this.lastUrl && this.contextGeneration !== getAudioContextGeneration()) {
      await this.load(this.lastUrl);
    }
    if (!this.dryBuffer) {
      throw new Error("Audio nije učitan.");
    }

    const ctx = await resumeAudioContext();
    this.ctx = ctx;
    this.stop(false);

    await ensureCompressorWorklet(ctx);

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

    const targetWorklet = new AudioWorkletNode(ctx, PROCESSOR_NAME, {
      numberOfInputs: 1,
      numberOfOutputs: 1,
      outputChannelCount: [2],
      parameterData: this.parameterData(this.targetParams)
    });
    targetWorklet.connect(targetGain);

    const studentWorklet = new AudioWorkletNode(ctx, PROCESSOR_NAME, {
      numberOfInputs: 1,
      numberOfOutputs: 1,
      outputChannelCount: [2],
      parameterData: this.parameterData(this.studentParams)
    });
    studentWorklet.port.onmessage = (
      event: MessageEvent<{ grDb?: number; thresholdDb?: number }>
    ) => {
      if (typeof event.data?.grDb === "number") {
        this.onGrDb?.(event.data.grDb, event.data.thresholdDb);
      }
    };
    studentWorklet.connect(studentGain);

    this.targetWorklet = targetWorklet;
    this.studentWorklet = studentWorklet;

    const now = ctx.currentTime;
    this.applyParams(targetWorklet, this.targetParams, now);
    this.applyParams(studentWorklet, this.studentParams, now);

    const source = ctx.createBufferSource();
    source.buffer = this.dryBuffer;
    source.loop = true;
    source.connect(targetWorklet);
    source.connect(studentWorklet);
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
    const targetWorklet = this.targetWorklet;
    const studentWorklet = this.studentWorklet;
    const master = this.master;
    const ctx = this.ctx;

    this.source = null;
    this.targetWorklet = null;
    this.studentWorklet = null;
    this.targetGain = null;
    this.studentGain = null;
    this.dryGain = null;
    this.master = null;
    this.listen = null;
    this.playing = false;
    this.onGrDb?.(0);

    if (studentWorklet) {
      studentWorklet.port.onmessage = null;
    }

    if (!source || !ctx) {
      return;
    }

    const disconnect = () => {
      try {
        source.disconnect();
      } catch {
        /* already disconnected */
      }
      try {
        targetWorklet?.disconnect();
      } catch {
        /* already disconnected */
      }
      try {
        studentWorklet?.disconnect();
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
    this.analysis = null;
    this.ctx = null;
    this.onGrDb = null;
  }

  private withAutoThreshold(params: CompressorParams): CompressorParams {
    if (!this.analysis) {
      return { ...params };
    }
    return {
      ...params,
      thresholdDb: thresholdForTargetGr(this.analysis, {
        ratio: params.ratio,
        attackMs: params.attackMs,
        releaseMs: params.releaseMs,
        kneeDb: params.kneeDb
      })
    };
  }

  private parameterData(params: CompressorParams): Record<string, number> {
    return {
      ratio: params.ratio,
      attackMs: params.attackMs,
      releaseMs: params.releaseMs,
      thresholdDb: params.thresholdDb,
      kneeDb: params.kneeDb,
      outputGainDb: params.outputGainDb
    };
  }

  private applyParams(worklet: AudioWorkletNode, params: CompressorParams, now: number): void {
    const data = this.parameterData(params);
    const map = worklet.parameters;
    for (const [name, value] of Object.entries(data)) {
      const p = map.get(name);
      if (!p) continue;
      p.cancelScheduledValues(now);
      p.value = value;
      p.setValueAtTime(value, now);
    }
    worklet.port.postMessage(data);
  }

  private ramp(node: GainNode, target: number, now: number, duration: number): void {
    node.gain.cancelScheduledValues(now);
    node.gain.setValueAtTime(node.gain.value, now);
    node.gain.linearRampToValueAtTime(target, now + duration);
  }
}
