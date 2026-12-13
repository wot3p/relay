import fs from 'node:fs';

/**
 * Minimalist Studio Product-Film Soundtrack & Tactile UI SFX Generator (v2)
 * Warm Rhodes/felt-piano harmonic bed + crisp minimal percussion + synchronized keyboard & shutter SFX.
 * Outputs 48 kHz 16-bit Stereo PCM WAV locked to the exact 34.00s / 120 BPM v2 timeline.
 */
export function generatePromoAudioWav(outPath, durationSec = 34.0) {
  const sampleRate = 48000;
  const numSamples = Math.floor(durationSec * sampleRate);
  const left = new Float32Array(numSamples);
  const right = new Float32Array(numSamples);

  const TWO_PI = Math.PI * 2;
  const clamp = (v, a, b) => Math.max(a, Math.min(b, v));

  // Deterministic PRNG
  let seed = 0x7A41E9B3;
  function rand() {
    seed = (seed * 1664525 + 1013904223) >>> 0;
    return (seed / 0xFFFFFFFF) * 2 - 1;
  }

  function addStereo(startSec, durSec, fn) {
    const startIdx = Math.max(0, Math.floor(startSec * sampleRate));
    const len = Math.min(numSamples - startIdx, Math.floor(durSec * sampleRate));
    for (let i = 0; i < len; i++) {
      const lt = i / sampleRate;
      const [l, r] = fn(lt, durSec);
      left[startIdx + i] += l;
      right[startIdx + i] += r;
    }
  }

  // ------------------------------------------------------------------
  // 1. WARM FELT-PIANO / RHODES STUDIO CHORDS (Am9 -> Fmaj9 -> Cmaj9 -> G6)
  // ------------------------------------------------------------------
  const chords = [
    [110.00, 164.81, 196.00, 246.94, 329.63], // Am9
    [87.31,  174.61, 220.00, 261.63, 329.63], // Fmaj9
    [130.81, 196.00, 246.94, 293.66, 329.63], // Cmaj9
    [98.00,  164.81, 196.00, 246.94, 293.66]  // G6
  ];

  // Strike warm electric-piano voicings every 2.0s (4 beats @ 120 BPM)
  for (let bar = 0; bar < 16; bar++) {
    const barStart = bar * 2.0;
    if (barStart >= 31.2) break;
    const chord = chords[bar % chords.length];
    const barGain = bar === 0 ? 0.14 : (barStart >= 14.0 && barStart < 19.0 ? 0.17 : 0.19);

    chord.forEach((freq, idx) => {
      const strum = idx * 0.016; // subtle human hand strum
      const pan = 0.34 + (idx / (chord.length - 1)) * 0.32;
      addStereo(barStart + strum, 2.35, (lt) => {
        const atk = 1 - Math.exp(-lt * 160);
        const bodyEnv = Math.exp(-lt * 1.45) * atk;
        const tineEnv = Math.exp(-lt * 11.0) * atk;
        const fundamental = Math.sin(TWO_PI * freq * lt);
        const second = 0.24 * Math.sin(TWO_PI * freq * 2 * lt) * Math.exp(-lt * 3.5);
        const tine = 0.10 * Math.sin(TWO_PI * freq * 3 * lt) * tineEnv;
        const sig = (fundamental + second + tine) * bodyEnv * barGain * (idx === 0 ? 0.85 : 0.55);
        return [sig * (1 - pan) * 1.65, sig * pan * 1.65];
      });
    });
  }

  // ------------------------------------------------------------------
  // 2. TIGHT MINIMALIST STUDIO PULSE (3.5s -> 31.0s @ 120 BPM)
  // ------------------------------------------------------------------
  const subNotes = [55.00, 43.65, 65.41, 49.00]; // A1, F1, C2, G1
  for (let beat = 7; beat < 62; beat++) {
    const startSec = beat * 0.5;
    const isDownbeat = beat % 4 === 0;
    const isSnarePos = beat % 4 === 2;

    // Warm muted studio kick (dry, punchy, not EDM)
    addStereo(startSec, 0.19, (lt) => {
      const freq = 40 + 74 * Math.exp(-lt * 38);
      const env = Math.exp(-lt * 18) * (1 - Math.exp(-lt * 480));
      const sig = Math.tanh(Math.sin(TWO_PI * freq * lt) * env * 0.44) * (isDownbeat ? 0.34 : 0.26);
      return [sig, sig];
    });

    // Crisp rimshot / soft wood click on beats 2 & 4
    if (isSnarePos && startSec >= 4.0 && startSec < 30.8) {
      let lp = 0;
      addStereo(startSec, 0.055, (lt) => {
        const n = rand();
        lp = lp * 0.45 + n * 0.55;
        const rim = Math.sin(TWO_PI * 820 * lt) * Math.exp(-lt * 85) * 0.55;
        const snap = (n - lp) * Math.exp(-lt * 110) * 0.45;
        const s = (rim + snap) * 0.14;
        return [s * 0.92, s * 1.08];
      });
    }

    // Fine brushed shaker on off-beats
    if (startSec >= 4.0 && startSec < 30.5) {
      let lp = 0;
      addStereo(startSec + 0.25, 0.038, (lt) => {
        const w = rand();
        const hp = w - lp;
        lp = lp * 0.55 + w * 0.45;
        const s = hp * Math.exp(-lt * 110) * 0.038;
        return [s * 0.88, s * 1.12];
      });
    }

    // Subtle deep warm sub-bass note on bar downbeats
    if (isDownbeat && startSec >= 4.0 && startSec < 30.5) {
      const bf = subNotes[Math.floor(beat / 4) % subNotes.length];
      addStereo(startSec + 0.02, 1.35, (lt) => {
        const env = Math.exp(-lt * 2.4) * (1 - Math.exp(-lt * 95));
        const s = (Math.sin(TWO_PI * bf * lt) + 0.18 * Math.sin(TWO_PI * bf * 2 * lt)) * env * 0.18;
        return [s, s];
      });
    }
  }

  // ------------------------------------------------------------------
  // 3. SYNCHRONIZED TACTILE UI & EDITORIAL CUT SFX (EXACT v2 TIMELINE)
  // ------------------------------------------------------------------
  function addMechanicalKey(timeSec, amp = 0.30, pitch = 1.0) {
    addStereo(timeSec, 0.062, (lt) => {
      const thock = Math.sin(TWO_PI * (185 * pitch * Math.exp(-lt * 52) + 68) * lt) * Math.exp(-lt * 65);
      const cap = (Math.sin(TWO_PI * 2650 * pitch * lt) * 0.4 + rand() * 0.6) * Math.exp(-lt * 290);
      const s = (thock * 0.72 + cap * 0.36) * amp;
      return [s, s];
    });
  }

  function addShutterCut(timeSec, amp = 0.22) {
    let lp = 0;
    addStereo(timeSec, 0.065, (lt) => {
      const n = rand();
      lp = lp * 0.35 + n * 0.65;
      const body = Math.sin(TWO_PI * (240 * Math.exp(-lt * 60) + 90) * lt) * Math.exp(-lt * 70);
      const air = (n - lp) * Math.exp(-lt * 130) * 0.65;
      const s = (body * 0.65 + air * 0.55) * amp;
      return [s * 0.96, s * 1.04];
    });
  }

  function addSoftPop(timeSec, freq = 660, amp = 0.16) {
    addStereo(timeSec, 0.16, (lt) => {
      const f = freq * (1 + 0.18 * Math.exp(-lt * 45));
      const env = Math.exp(-lt * 22) * (1 - Math.exp(-lt * 340));
      const s = (Math.sin(TWO_PI * f * lt) + 0.2 * Math.sin(TWO_PI * f * 2 * lt) * Math.exp(-lt * 30)) * env * amp;
      return [s, s];
    });
  }

  function addSubtleAir(centerSec, durSec = 0.42, amp = 0.11) {
    let lp = 0;
    addStereo(centerSec - durSec * 0.45, durSec, (lt, d) => {
      const p = lt / d;
      const bell = Math.sin(p * Math.PI);
      const cutoff = 0.03 + 0.18 * bell * bell;
      const n = rand();
      lp += cutoff * (n - lp);
      const s = lp * bell * bell * amp;
      return [s * (0.7 + 0.3 * (1 - p)), s * (0.7 + 0.3 * p)];
    });
  }

  // Scene 1: Emblem draw (0.12s) + Editorial typography cut (1.25s) + Discord entry (3.50s)
  addSoftPop(0.14, 523.25, 0.12);
  addShutterCut(1.25, 0.20);
  addSubtleAir(3.48, 0.48, 0.12);

  // Scene 2: Real Discord — Mouse drag click (4.65s), Alt+T (5.88s) + Relay overlay pop (5.98s)
  addMechanicalKey(4.65, 0.18, 1.35);
  addMechanicalKey(5.88, 0.36, 0.92);
  addSoftPop(5.98, 783.99, 0.16);

  // Scene 2: Cursor clicks composer (8.70s) + natural Russian typing (8.78 -> 10.60s)
  addMechanicalKey(8.70, 0.18, 1.30);
  const typeTimes = [
    8.78, 8.86, 8.95, 9.03, 9.10, 9.21, 9.29, 9.37, 9.48, 9.56,
    9.64, 9.73, 9.81, 9.93, 10.01, 10.09, 10.18, 10.27, 10.36, 10.45, 10.55
  ];
  typeTimes.forEach((kt, i) => {
    addMechanicalKey(kt, 0.11 + (i % 3) * 0.015, 0.94 + (i % 5) * 0.035);
  });

  // Scene 2: Live Outgoing Overlay glides in (9.88s)
  addSoftPop(9.88, 659.25, 0.11);

  // Scene 2: Alt+G press (11.02s) + clean swap confirmation (11.20s) + Enter send (12.55s) + reaction pop (13.25s)
  addMechanicalKey(11.02, 0.40, 0.88);
  addSoftPop(11.18, 880.00, 0.16);
  addSoftPop(11.27, 1174.66, 0.13);
  addMechanicalKey(12.55, 0.34, 0.80);
  addSoftPop(12.60, 587.33, 0.14);
  addSoftPop(13.25, 987.77, 0.10);

  // Scene 3: Hard cut to Gallery White (14.50s) + RU->UK to UK->RU switch click (16.70s)
  addShutterCut(14.50, 0.28);
  addMechanicalKey(16.70, 0.28, 1.12);
  addSoftPop(16.76, 783.99, 0.14);

  // Scene 4: 8 Beat-Locked Architectural Theme Wipes (19.0s -> 22.5s) + 3-Window Stack (23.0s)
  const themePitches = [523.25, 587.33, 659.25, 698.46, 783.99, 880.00, 987.77, 1046.50];
  themePitches.forEach((freq, i) => {
    const bt = 19.0 + i * 0.50;
    addShutterCut(bt, 0.22);
    addSoftPop(bt + 0.01, freq, 0.095);
  });
  addSubtleAir(23.02, 0.50, 0.14);
  addShutterCut(23.00, 0.24);

  // Scene 5: Apple-style Big Typographic Cuts (24.5s, 26.0s Gallery White, 27.5s Obsidian)
  addShutterCut(24.50, 0.30);
  addShutterCut(26.00, 0.32);
  addShutterCut(27.50, 0.30);

  // Scene 6: Quick Translate (29.0s) + Studio Finale Warm Piano Resolution (31.40s -> 33.9s)
  addShutterCut(29.00, 0.24);
  addSoftPop(29.08, 783.99, 0.14);

  const finaleVoicing = [110.00, 164.81, 220.00, 261.63, 329.63, 493.88]; // Am9 lush resolution
  finaleVoicing.forEach((freq, idx) => {
    const strum = idx * 0.022;
    const pan = 0.30 + (idx / (finaleVoicing.length - 1)) * 0.40;
    addStereo(31.40 + strum, 2.55, (lt) => {
      const env = Math.exp(-lt * 1.05) * (1 - Math.exp(-lt * 120));
      const tone = Math.sin(TWO_PI * freq * lt) + 0.20 * Math.sin(TWO_PI * freq * 2 * lt) * Math.exp(-lt * 3.0);
      const s = tone * env * (idx < 2 ? 0.16 : 0.11);
      return [s * (1 - pan) * 1.65, s * pan * 1.65];
    });
  });

  // ------------------------------------------------------------------
  // 4. CLEAN MASTER LIMITER + 16-BIT PCM WAV WRITER
  // ------------------------------------------------------------------
  let peak = 0.001;
  for (let i = 0; i < numSamples; i++) {
    left[i] = Math.tanh(left[i] * 1.12);
    right[i] = Math.tanh(right[i] * 1.12);
    const a = Math.max(Math.abs(left[i]), Math.abs(right[i]));
    if (a > peak) peak = a;
  }
  const norm = Math.min(1.0, 0.91 / peak);

  const dataBytes = numSamples * 4;
  const buf = Buffer.alloc(44 + dataBytes);
  buf.write('RIFF', 0);
  buf.writeUInt32LE(36 + dataBytes, 4);
  buf.write('WAVE', 8);
  buf.write('fmt ', 12);
  buf.writeUInt32LE(16, 16);
  buf.writeUInt16LE(1, 20);
  buf.writeUInt16LE(2, 22);
  buf.writeUInt32LE(sampleRate, 24);
  buf.writeUInt32LE(sampleRate * 4, 28);
  buf.writeUInt16LE(4, 32);
  buf.writeUInt16LE(16, 34);
  buf.write('data', 36);
  buf.writeUInt32LE(dataBytes, 40);

  let off = 44;
  for (let i = 0; i < numSamples; i++) {
    const l = Math.round(clamp(left[i] * norm, -1, 1) * 32767);
    const r = Math.round(clamp(right[i] * norm, -1, 1) * 32767);
    buf.writeInt16LE(l, off);
    buf.writeInt16LE(r, off + 2);
    off += 4;
  }

  fs.writeFileSync(outPath, buf);
  return { outPath, durationSec, sampleRate, bytes: buf.length };
}

if (process.argv[1] && process.argv[1].endsWith('synth-audio.mjs')) {
  const out = process.argv[2] || './out/soundtrack.wav';
  const info = generatePromoAudioWav(out);
  console.log(`Generated v2 soundtrack WAV: ${info.outPath} (${(info.bytes / 1024 / 1024).toFixed(2)} MB)`);
}
