import { resumeAudioContext } from "./audioContext";

function playTone(
  ctx: AudioContext,
  frequencyHz: number,
  start: number,
  durationSec: number,
  type: OscillatorType,
  peakGain: number
) {
  const osc = ctx.createOscillator();
  const gain = ctx.createGain();
  osc.type = type;
  osc.frequency.setValueAtTime(frequencyHz, start);
  gain.gain.setValueAtTime(0.0001, start);
  gain.gain.exponentialRampToValueAtTime(peakGain, start + 0.008);
  gain.gain.exponentialRampToValueAtTime(0.0001, start + durationSec);
  osc.connect(gain);
  gain.connect(ctx.destination);
  osc.start(start);
  osc.stop(start + durationSec + 0.02);
}

export async function playAnswerCue(isCorrect: boolean): Promise<void> {
  const ctx = await resumeAudioContext();
  const t = ctx.currentTime;
  if (isCorrect) {
    playTone(ctx, 880, t, 0.09, "sine", 0.16);
    playTone(ctx, 1320, t + 0.06, 0.11, "sine", 0.16);
    return;
  }
  playTone(ctx, 220, t, 0.11, "triangle", 0.18);
  playTone(ctx, 165, t + 0.07, 0.13, "triangle", 0.16);
}
