import { getAudioBuffer } from "./AudioBufferCache";
import { getAudioContextGeneration, MASTER_GAIN, resumeAudioContext } from "./audioContext";

const FADE_IN = 0.01;
const FADE_OUT = 0.015;
const CROSSFADE = 0.01;

export type ClientDspEffect =
  | { kind: "eq"; frequencyHz: number; gainDb: number; q: number; referencePadDb?: number }
  | { kind: "pan"; pan: number }
  | { kind: "gain"; gainDb: number; referencePadDb?: number }
  | { kind: "delay"; delayMs: number; feedback: number; wetMix: number; lowPassHz?: number | null };

/**
 * Klijentski Web Audio A/B player koji ucitava jedan cacheirani izvorni AudioBuffer
 * (AudioBufferCache) i u realnom vremenu sintetizira ciljni DSP efekt (EQ, Pan, Gain, Delay)
 * paralelno s izvornim (dry) signalom — bez ikakvog serverskog renderiranja i bez skoka faze.
 */
export class ClientDspPlayer {
  private ctx: AudioContext | null = null;
  private buffer: AudioBuffer | null = null;
  private source: AudioBufferSourceNode | null = null;
  private effectNodes: AudioNode[] = [];
  private targetGain: GainNode | null = null;
  private dryGain: GainNode | null = null;
  private master: GainNode | null = null;
  private listen: GainNode | null = null;

  private effect: ClientDspEffect = { kind: "gain", gainDb: 0, referencePadDb: 0 };
  private hearDry = false;
  private volume = 0.8;
  private playing = false;
  private lastUrl: string | null = null;
  private contextGeneration = 0;

  async load(url: string): Promise<void> {
    this.stop(false);
    this.lastUrl = url;

    const ctx = await resumeAudioContext();
    this.ctx = ctx;
    this.contextGeneration = getAudioContextGeneration();
    this.buffer = await getAudioBuffer(url);
  }

  setEffect(effect: ClientDspEffect): void {
    this.effect = { ...effect };
  }

  setHearDry(dry: boolean): void {
    this.hearDry = dry;
    if (!this.ctx || !this.targetGain || !this.dryGain || !this.playing) {
      return;
    }

    const now = this.ctx.currentTime;
    const padLinear = this.dryReferenceLinear();
    this.ramp(this.targetGain, this.hearDry ? 0 : 1, now, CROSSFADE);
    this.ramp(this.dryGain, this.hearDry ? padLinear : 0, now, CROSSFADE);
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
    if (!this.buffer) {
      throw new Error("Audio nije učitan.");
    }

    const ctx = await resumeAudioContext();
    this.ctx = ctx;
    this.stop(false);

    const master = ctx.createGain();
    const listen = ctx.createGain();
    const targetGain = ctx.createGain();
    const dryGain = ctx.createGain();

    const padLinear = this.dryReferenceLinear();
    targetGain.gain.value = this.hearDry ? 0 : 1;
    dryGain.gain.value = this.hearDry ? padLinear : 0;

    targetGain.connect(master);
    dryGain.connect(master);

    master.gain.value = 0;
    listen.gain.value = this.volume;
    master.connect(listen);
    listen.connect(ctx.destination);

    const source = ctx.createBufferSource();
    source.buffer = this.buffer;
    source.loop = true;

    // Dry reference branch (always phase-locked with target branch)
    source.connect(dryGain);

    // Target DSP branch
    const effectNodes = this.wireEffect(ctx, source, targetGain);

    const now = ctx.currentTime;
    source.start(now);

    master.gain.setValueAtTime(0, now);
    master.gain.linearRampToValueAtTime(MASTER_GAIN, now + FADE_IN);

    this.master = master;
    this.listen = listen;
    this.targetGain = targetGain;
    this.dryGain = dryGain;
    this.source = source;
    this.effectNodes = effectNodes;
    this.playing = true;
  }

  stop(fade = true): void {
    const source = this.source;
    const effectNodes = this.effectNodes;
    const master = this.master;
    const ctx = this.ctx;

    this.source = null;
    this.effectNodes = [];
    this.targetGain = null;
    this.dryGain = null;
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
      for (const node of effectNodes) {
        try {
          node.disconnect();
        } catch {
          /* already disconnected */
        }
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
    this.buffer = null;
    this.ctx = null;
  }

  private dryReferenceLinear(): number {
    if (this.effect.kind === "eq") {
      return 10 ** ((this.effect.referencePadDb ?? -6.0) / 20);
    }
    if (this.effect.kind === "gain") {
      return 10 ** ((this.effect.referencePadDb ?? -12.0) / 20);
    }
    return 1;
  }

  private wireEffect(ctx: AudioContext, input: AudioNode, output: AudioNode): AudioNode[] {
    const created: AudioNode[] = [];

    switch (this.effect.kind) {
      case "eq": {
        const nyquist = ctx.sampleRate / 2 - 1;
        const filter = ctx.createBiquadFilter();
        filter.type = "peaking";
        filter.frequency.value = Math.min(Math.max(this.effect.frequencyHz, 20), nyquist);
        filter.gain.value = this.effect.gainDb;
        filter.Q.value = Math.max(this.effect.q, 0.05);

        const pad = ctx.createGain();
        pad.gain.value = 10 ** ((this.effect.referencePadDb ?? -6.0) / 20);

        input.connect(filter);
        filter.connect(pad);
        pad.connect(output);
        created.push(filter, pad);
        break;
      }

      case "pan": {
        // Mono-sum input cleanly before applying equal-power StereoPannerNode
        const mono = ctx.createGain();
        mono.channelCount = 1;
        mono.channelCountMode = "explicit";
        mono.channelInterpretation = "speakers";

        const panner = ctx.createStereoPanner();
        panner.pan.value = Math.min(1, Math.max(-1, this.effect.pan / 100));

        input.connect(mono);
        mono.connect(panner);
        panner.connect(output);
        created.push(mono, panner);
        break;
      }

      case "gain": {
        const scale = ctx.createGain();
        const padDb = this.effect.referencePadDb ?? -12.0;
        scale.gain.value = 10 ** ((padDb + this.effect.gainDb) / 20);

        input.connect(scale);
        scale.connect(output);
        created.push(scale);
        break;
      }

      case "delay": {
        const wetMix = Math.min(1, Math.max(0, this.effect.wetMix));
        const feedback = Math.min(0.92, Math.max(0, this.effect.feedback));
        const delaySec = Math.min(2.0, Math.max(0.001, this.effect.delayMs / 1000));

        const direct = ctx.createGain();
        direct.gain.value = 1 - wetMix;
        input.connect(direct);
        direct.connect(output);
        created.push(direct);

        const delayNode = ctx.createDelay(2.0);
        delayNode.delayTime.value = delaySec;
        input.connect(delayNode);
        created.push(delayNode);

        let wetTail: AudioNode = delayNode;
        if (this.effect.lowPassHz && this.effect.lowPassHz > 0) {
          const nyquist = ctx.sampleRate / 2 - 1;
          const lp = ctx.createBiquadFilter();
          lp.type = "lowpass";
          lp.frequency.value = Math.min(Math.max(this.effect.lowPassHz, 200), nyquist);
          // Linear Q=0.707 in Web Audio lowpass is 20*log10(0.707) ≈ -3.01 dB
          lp.Q.value = 20 * Math.log10(0.707);
          delayNode.connect(lp);
          wetTail = lp;
          created.push(lp);
        }

        if (feedback > 0) {
          const fb = ctx.createGain();
          fb.gain.value = feedback;
          wetTail.connect(fb);
          fb.connect(delayNode);
          created.push(fb);
        }

        const wet = ctx.createGain();
        wet.gain.value = wetMix;
        wetTail.connect(wet);
        wet.connect(output);
        created.push(wet);
        break;
      }
    }

    return created;
  }

  private ramp(node: GainNode, target: number, now: number, duration: number): void {
    node.gain.cancelScheduledValues(now);
    node.gain.setValueAtTime(node.gain.value, now);
    node.gain.linearRampToValueAtTime(target, now + duration);
  }
}
