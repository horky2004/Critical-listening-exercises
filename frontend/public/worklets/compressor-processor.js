// Deterministicki stereo-linked feedforward kompresor za EX07.
// 1:1 algoritamski paritet s backend C# DspProcessors.ApplyCompressor.
const ZERO_MS_FLOOR = 0.5;

class CllCompressorProcessor extends AudioWorkletProcessor {
  static get parameterDescriptors() {
    return [
      { name: "ratio", defaultValue: 4, minValue: 1, maxValue: 20, automationRate: "k-rate" },
      { name: "attackMs", defaultValue: 10, minValue: 0, maxValue: 500, automationRate: "k-rate" },
      { name: "releaseMs", defaultValue: 150, minValue: 0, maxValue: 2000, automationRate: "k-rate" },
      { name: "thresholdDb", defaultValue: -18, minValue: -60, maxValue: 0, automationRate: "k-rate" },
      { name: "kneeDb", defaultValue: 3, minValue: 0, maxValue: 24, automationRate: "k-rate" },
      { name: "outputGainDb", defaultValue: 0, minValue: -24, maxValue: 24, automationRate: "k-rate" }
    ];
  }

  constructor() {
    super();
    this.envDb = 0.0;
    this.meterCounter = 0;
    this.windowMinEnvDb = 0.0;
    this.override = null;
    this.port.onmessage = (event) => {
      const data = event.data;
      if (data && typeof data === "object" && typeof data.thresholdDb === "number") {
        this.override = data;
      }
    };
  }

  process(inputs, outputs, parameters) {
    const input = inputs[0];
    const output = outputs[0];
    if (!input || input.length === 0 || !output || output.length === 0) {
      return true;
    }

    const inL = input[0];
    const inR = input.length > 1 ? input[1] : input[0];
    const outL = output[0];
    const outR = output.length > 1 ? output[1] : null;
    const frames = inL.length;
    const over = this.override;

    const ratio = Math.max(over?.ratio ?? parameters.ratio[0], 1.0);
    const attackMs = over?.attackMs ?? parameters.attackMs[0];
    const releaseMs = over?.releaseMs ?? parameters.releaseMs[0];
    const thresholdDb = over?.thresholdDb ?? parameters.thresholdDb[0];
    const kneeDb = Math.max(over?.kneeDb ?? parameters.kneeDb[0], 0.0);
    const outputGainDb = over?.outputGainDb ?? parameters.outputGainDb[0];

    const effAttackSec = Math.max(attackMs, ZERO_MS_FLOOR) / 1000.0;
    const effReleaseSec = Math.max(releaseMs, ZERO_MS_FLOOR) / 1000.0;
    const attackCoeff = Math.exp(-1.0 / (effAttackSec * sampleRate));
    const releaseCoeff = Math.exp(-1.0 / (effReleaseSec * sampleRate));
    const outLinear = Math.pow(10.0, outputGainDb / 20.0);
    const halfKnee = kneeDb * 0.5;
    const invRatioMinusOne = 1.0 / ratio - 1.0;

    let envDb = this.envDb;

    for (let i = 0; i < frames; i++) {
      const sL = inL[i];
      const sR = inR[i];
      const peak = Math.max(Math.abs(sL), Math.abs(sR));
      const levelDb = peak > 1e-6 ? 20.0 * Math.log10(peak) : -120.0;

      let gainReductionDb;
      if (kneeDb > 0.0 && levelDb > thresholdDb - halfKnee && levelDb < thresholdDb + halfKnee) {
        const delta = levelDb - thresholdDb + halfKnee;
        gainReductionDb = (invRatioMinusOne * (delta * delta)) / (2.0 * kneeDb);
      } else if (levelDb > thresholdDb) {
        gainReductionDb = invRatioMinusOne * (levelDb - thresholdDb);
      } else {
        gainReductionDb = 0.0;
      }

      if (gainReductionDb < envDb) {
        envDb = attackCoeff * envDb + (1.0 - attackCoeff) * gainReductionDb;
      } else {
        envDb = releaseCoeff * envDb + (1.0 - releaseCoeff) * gainReductionDb;
      }

      if (envDb < this.windowMinEnvDb) {
        this.windowMinEnvDb = envDb;
      }

      const gain = Math.pow(10.0, envDb / 20.0) * outLinear;
      outL[i] = sL * gain;
      if (outR) {
        outR[i] = sR * gain;
      }
    }

    this.envDb = envDb;
    this.meterCounter += frames;
    if (this.meterCounter >= 2048) {
      this.meterCounter = 0;
      this.port.postMessage({ grDb: this.windowMinEnvDb, thresholdDb });
      this.windowMinEnvDb = 0.0;
    }

    return true;
  }
}

registerProcessor("cll-compressor-v3", CllCompressorProcessor);
